using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Ordering;

/// <summary>
/// What a Table Message says: exactly one of a preset or the Staff member's own text, trimmed and short enough. Made
/// only through <see cref="From"/>, so it is never anything else.
/// </summary>
public sealed record TableMessageWords
{
    private static readonly Refusal PresetOrText = Refusal.Invalid("Pick a preset message or write one.");

    private static readonly Refusal LongText =
        Refusal.Invalid($"A Table Message has at most {TableMessage.MaxTextLength} characters.");

    private TableMessageWords(TableMessagePreset? preset, string? text) => (Preset, Text) = (preset, text);

    /// <summary>One of the fixed messages; null for free text.</summary>
    public TableMessagePreset? Preset { get; }

    /// <summary>The Staff member's own words; null for a preset.</summary>
    public string? Text { get; }

    /// <summary>The words a request names, the preset by its name; or why they can't be sent.</summary>
    public static Outcome<TableMessageWords> From(string? preset, string? text)
    {
        var trimmed = text?.Trim();
        if ((preset is null) == string.IsNullOrEmpty(trimmed))
        {
            return PresetOrText;
        }

        if (preset is not null)
        {
            return Enum.GetNames<TableMessagePreset>().Contains(preset)
                ? new TableMessageWords(Enum.Parse<TableMessagePreset>(preset), null)
                : Refusal.Invalid($"There is no preset Table Message \"{preset}\".");
        }

        return trimmed!.Length > TableMessage.MaxTextLength ? LongText : new TableMessageWords(null, trimmed);
    }
}

/// <summary>A Table Message as every phone at the Table reads it; no Staff name reaches the phones.</summary>
public sealed record GuestTableMessage(Guid Id, TableMessagePreset? Preset, string? Text, DateTimeOffset SentAt);

/// <summary>A Table Message went to <paramref name="Visit"/>: its phones are told.</summary>
public sealed record TableMessageSent(TableVisit Visit);

/// <summary>
/// Table Messages: any Staff member sends a preset or a short text from a Table's card to every phone there, at most
/// <see cref="TableMessage.MaxPerTable"/> to one Table within <see cref="TableMessage.LimitWindow"/>. The unit of work
/// is scoped to the Restaurant already.
/// </summary>
public sealed class TableMessages(KhaidaiDb db, TableJoining joining, TimeProvider clock)
{
    /// <summary>
    /// Sends the message to every phone on the Table's current visit. A Table no phone has joined is refused: the
    /// message would wait on the visit and greet whoever sits down next.
    /// </summary>
    public async Task<Outcome<TableMessageSent>> Send(Guid tableId, TableMessageWords words, StaffHand by)
    {
        // Messages to one Table are counted one after another, however many Staff send at once.
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Tables.LockSingleOrDefault(t => t.Id, tableId) is not { DeletedAt: null } table)
        {
            return Refusal.NotFound();
        }

        if (!await db.JoinedPhones.AnyAsync(p => p.VisitId == table.VisitId && p.RemovedAt == null))
        {
            return Refusal.Conflict($"No phone has joined Table {table.Label} yet.");
        }

        var now = clock.GetUtcNow();
        if (await TooSoon(table, now) is { } tooSoon)
        {
            return tooSoon;
        }

        db.TableMessages.Add(new TableMessage
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = db.RestaurantId,
            TableId = table.Id,
            VisitId = table.VisitId,
            Preset = words.Preset,
            Text = words.Text,
            SentAt = now,
            SentByStaffId = by.StaffMemberId,
            SentByName = by.Name,
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new TableMessageSent(new TableVisit(table.VisitId));
    }

    /// <summary>Every message of the Table's current visit, oldest first, or why this phone may not read them.</summary>
    public async Task<Outcome<List<GuestTableMessage>>> AtTable(string tableKey, string deviceToken)
    {
        var table = await db.Tables.SingleAsync(t => t.Key == tableKey);
        if (await joining.PhoneAt(table, deviceToken) is null)
        {
            return TableJoining.NotJoined;
        }

        return await db.TableMessages
            .Where(m => m.VisitId == table.VisitId)
            .OrderBy(m => m.SentAt)
            .Select(m => new GuestTableMessage(m.Id, m.Preset, m.Text, m.SentAt))
            .ToListAsync();
    }

    /// <summary>Refuses a message over the Table's limit, saying how long until the oldest drops out of the window.</summary>
    private async Task<Refusal?> TooSoon(Table table, DateTimeOffset now)
    {
        var recent = await db.TableMessages
            .Where(m => m.TableId == table.Id && m.SentAt > now - TableMessage.LimitWindow)
            .OrderByDescending(m => m.SentAt)
            .Select(m => m.SentAt)
            .Take(TableMessage.MaxPerTable)
            .ToListAsync();

        if (recent.Count < TableMessage.MaxPerTable)
        {
            return null;
        }

        var wait = recent[^1] + TableMessage.LimitWindow - now;
        var minutes = (int)Math.Ceiling(wait.TotalMinutes);

        return Refusal.TooSoon(
            $"Table {table.Label} was sent {TableMessage.MaxPerTable} Table Messages in the last "
            + $"{TableMessage.LimitWindow.TotalMinutes:0} minutes. Wait {minutes} "
            + $"{(minutes == 1 ? "minute" : "minutes")} before sending another.",
            (int)Math.Ceiling(wait.TotalSeconds),
            TableMessage.LimitName);
    }
}
