using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Tenancy;

/// <summary>
/// A Manager sets up the Restaurant's Tables once: adds each by its label, and deletes one that is gone, which
/// stops its QR code working. Every Role reads the Tables with their current Table Codes. The unit of work is
/// scoped to the Restaurant already.
/// </summary>
public sealed class TableSetup(KhaidaiDb db, TimeProvider clock)
{
    public const int MaxLabelLength = 30;

    private const int MaxSaveAttempts = 5;

    private const string LabelIndex = "IX_Tables_RestaurantId_Label";

    /// <summary>The Restaurant's Tables in use (not deleted), by label as people sort them: "2" before "10".</summary>
    public async Task<IReadOnlyList<Table>> List()
    {
        var tables = await db.Tables.Where(t => t.DeletedAt == null).ToListAsync();

        return tables.OrderBy(t => t.Label, LabelOrder.Instance).ToList();
    }

    /// <summary>What the QR cards print: the Restaurant, and its Tables in use.</summary>
    public async Task<(Restaurant Restaurant, IReadOnlyList<Table> Tables)> QrCards()
    {
        var restaurantId = db.RestaurantId;
        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == restaurantId);

        return (restaurant, await List());
    }

    /// <summary>
    /// Why Guests can't use the Table with this key any more: a Manager deleted it. Null while it is in use.
    /// </summary>
    public async Task<Refusal?> WhyGone(string tableKey) =>
        await db.Tables.AnyAsync(t => t.Key == tableKey && t.DeletedAt != null) ? Table.NoLongerExists : null;

    public async Task<Outcome<Table>> Add(string label)
    {
        label = label.Trim();
        if (label.Length is 0 or > MaxLabelLength)
        {
            return Refusal.Invalid(
                $"A Table needs a label of up to {MaxLabelLength} characters, such as 7 or Patio 2.");
        }

        // A new key is random; should it ever be another Table's (of any Restaurant), the next one won't be.
        for (var attempt = 1; ; attempt++)
        {
            var table = Table.Add(db.RestaurantId, label);
            db.Tables.Add(table);

            try
            {
                await db.SaveChangesAsync();

                return table;
            }
            catch (DbUpdateException e) when (e.UniqueViolation() is { } unique)
            {
                db.ChangeTracker.Clear();

                if (unique.ConstraintName == LabelIndex)
                {
                    return Refusal.Conflict($"There is a Table {label} already.");
                }

                if (attempt == MaxSaveAttempts)
                {
                    throw;
                }
            }
        }
    }

    /// <summary>Deletes a Table, so its QR code stops working; not while the Table's Order is still open.</summary>
    public async Task<Outcome<Saved>> Delete(Guid id)
    {
        if (await db.Tables.SingleOrDefaultAsync(t => t.Id == id && t.DeletedAt == null) is not { } table)
        {
            return Refusal.NotFound();
        }

        if (await db.Orders.AnyAsync(o => o.TableId == id && o.ClosedAt == null))
        {
            return Refusal.Conflict(
                $"Table {table.Label} has an open Order. Close it before deleting the Table.");
        }

        table.DeletedAt = clock.GetUtcNow();
        await db.SaveChangesAsync();

        return Saved.Now;
    }

    /// <summary>Labels in the order people expect: numbers by value ("2" before "10"), then the rest by name.</summary>
    private sealed class LabelOrder : IComparer<string>
    {
        public static readonly LabelOrder Instance = new();

        public int Compare(string? x, string? y) =>
            (int.TryParse(x, out var a), int.TryParse(y, out var b)) switch
            {
                (true, true) => a.CompareTo(b),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.Compare(x, y, StringComparison.OrdinalIgnoreCase),
            };
    }
}
