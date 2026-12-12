using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;
using Khaidai.Core.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Planning;

/// <summary>A Plan a phone opened, as "Choose Plan" lists it: how many dishes and people it has.</summary>
public sealed record OpenedPlan(Plan Plan, int Items, int People);

/// <summary>Why a chosen Plan's line came into the Cart as a disabled line: it can't be ordered now.</summary>
public enum NotOrderableNow
{
    /// <summary>Kitchen has marked it Sold Out for the rest of the business day.</summary>
    SoldOut,

    /// <summary>Its Category is outside its Serving Hours now.</summary>
    OutsideServingHours,
}

/// <summary>Why a pick was left out of the Cart.</summary>
public enum RemovedBecause
{
    /// <summary>Its Menu Item is no longer on the Menu: the Restaurant Hid it.</summary>
    NotOnMenu,

    /// <summary>Its Menu Item's Options changed, so it can't be ordered as it was picked.</summary>
    OptionsChanged,
}

/// <summary>
/// One pick of a chosen Plan, for the chooser's Cart: marked with <paramref name="PickedBy"/>, at today's
/// <paramref name="UnitPricePoisha"/>. With <paramref name="NotOrderable"/> it is a disabled line: never sent, not in
/// the total, until the Menu Item can be ordered again.
/// </summary>
public sealed record ChosenLine(
    PlanPick Pick,
    string PickedBy,
    Bilingual Name,
    long UnitPricePoisha,
    NotOrderableNow? NotOrderable,
    TimeOnly? AvailableFrom);

/// <summary>A dish whose price changed since it was picked, once however many people picked it.</summary>
public sealed record PriceChange(Bilingual Name, long WasPoisha, long NowPoisha);

/// <summary>A pick left out of the Cart, and why.</summary>
public sealed record RemovedPick(Bilingual Name, string PickedBy, RemovedBecause Because);

/// <summary>What changed since the Plan's picks were made: the "what changed" summary.</summary>
public sealed record PlanChanges(
    IReadOnlyList<PriceChange> Prices,
    IReadOnlyList<ChosenLine> NotOrderable,
    IReadOnlyList<RemovedPick> Removed);

/// <summary>A Plan chosen at the Table: everyone's picks for the chooser's Cart, and what changed.</summary>
public sealed record ChosenPlan(Plan Plan, IReadOnlyList<ChosenLine> Lines, PlanChanges Changes);

/// <summary>
/// Choosing a Plan at the Table: only a phone that entered the Table Code, and only a Plan for the Table's Restaurant.
/// Choosing only reads the Plan, so it is never used up. The Cart lives on the phone, so choosing only says what to
/// put in it, by the Menu as it is now. The unit of work is scoped to the Table's Restaurant already.
/// </summary>
public sealed class PlanChoosing(KhaidaiDb db, LinesOnMenu menu, Plans plans, TimeProvider clock)
{
    private static readonly Refusal NotAPlan = Refusal.Invalid("Type the Plan Code or paste the Plan link.");

    private static readonly Refusal NoPlanWithLink = Refusal.NotFound("No Plan has that link. It may have been deleted.");

    private const string NoPlanWithCode = "No Plan here has that Plan Code.";

    /// <summary>The Plans the seated phone opened for the Restaurant, the one it opened last first.</summary>
    public async Task<IReadOnlyList<OpenedPlan>> Opened(SeatedPhone seated)
    {
        var deviceToken = seated.DeviceToken;
        var opened = await (
                from opening in db.PlanOpenings
                join plan in db.Plans on opening.PlanId equals plan.Id
                where opening.DeviceToken == deviceToken
                orderby opening.OpenedAt descending, opening.Id descending
                select plan)
            .ToListAsync();

        var ids = opened.Select(p => p.Id).ToList();
        var people = (await db.PlanPeople.Where(p => ids.Contains(p.PlanId)).ToListAsync()).ToLookup(p => p.PlanId);

        return opened
            .Select(plan => new OpenedPlan(
                plan,
                people[plan.Id].Sum(p => p.Picks.Sum(pick => pick.Quantity)),
                people[plan.Id].Count()))
            .ToList();
    }

    /// <summary>
    /// Chooses the Plan that <paramref name="planText"/> names, a Plan Code or a Plan link from the one box: every
    /// person's picks, in the order they joined, become lines for the seated phone's Cart. The phone remembers the
    /// Plan.
    /// </summary>
    public async Task<Outcome<ChosenPlan>> Choose(SeatedPhone seated, string? planText)
    {
        var deviceToken = seated.DeviceToken;
        var found = PlanText.Read(planText) switch
        {
            PlanText.Key key => await ByKey(key.Value),
            PlanText.Code code => await ByCode(deviceToken, code.Value),
            _ => (Outcome<Plan>)NotAPlan,
        };
        if (found is not Outcome<Plan>.Done { Value: var plan })
        {
            return ((Outcome<Plan>.Refused)found).Refusal;
        }

        await plans.Remember(plan, deviceToken);

        return await Chosen(plan);
    }

    private async Task<Outcome<Plan>> ByKey(string key)
    {
        if (await plans.Find(key) is { } plan)
        {
            return plan;
        }

        return await db.RestaurantOfPlan(key) is { } elsewhere ? await ForAnotherRestaurant(elsewhere) : NoPlanWithLink;
    }

    /// <summary>
    /// The Plan with this Plan Code at the Restaurant. A wrong code counts toward the phone's lockout, one for another
    /// Restaurant's Plan too, so the codes of no Restaurant can be found by guessing.
    /// </summary>
    private async Task<Outcome<Plan>> ByCode(string deviceToken, string code)
    {
        // The phone's tries are counted one after another, however many it sends at once.
        await using var transaction = await db.Database.BeginTransactionAsync();
        var guesses = await LockGuesses(deviceToken);
        var now = clock.GetUtcNow();

        if (guesses.Lockout.LockedAt(now) is { } lockedUntil)
        {
            return LockedOut(lockedUntil);
        }

        var plan = await db.Plans.SingleOrDefaultAsync(p => p.Code == code);
        var count = guesses.Lockout.Count(plan is not null, now, PlanCodeGuesses.Rule);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        if (plan is not null)
        {
            return plan;
        }

        if (count is LockoutCount.JustLocked locked)
        {
            return LockedOut(locked.Until);
        }

        var elsewhere = await db.RestaurantsWithPlanCode(code);

        return elsewhere.Count > 0
            ? await ForAnotherRestaurant(elsewhere[0])
            : Refusal.WrongCredentials(
                NoPlanWithCode,
                triesLeft: PlanCodeGuesses.Rule.WrongTriesPerLockout - guesses.Lockout.WrongTries);
    }

    private static Refusal LockedOut(DateTimeOffset until) =>
        Refusal.LockedOut(
            "Too many wrong Plan Codes. "
            + $"Wait {PlanCodeGuesses.Rule.LockoutTime.TotalMinutes:0} minutes or ask a friend for the Plan link.",
            until);

    /// <summary>The phone's wrong Plan Codes at this Restaurant, started at none the first time, and locked.</summary>
    private async Task<PlanCodeGuesses> LockGuesses(string deviceToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "PlanCodeGuesses" ("Id", "RestaurantId", "DeviceToken", "WrongTries")
            VALUES ({Guid.CreateVersion7()}, {db.RestaurantId}, {deviceToken}, 0)
            ON CONFLICT ("RestaurantId", "DeviceToken") DO NOTHING
            """);

        return (await db.PlanCodeGuesses.LockSingleOrDefault(g => g.DeviceToken, deviceToken))!;
    }

    private async Task<Refusal> ForAnotherRestaurant(Guid restaurantId)
    {
        // Restaurants aren't Restaurant-owned rows, so any unit of work reads another's name.
        var name = await db.Restaurants.Where(r => r.Id == restaurantId).Select(r => r.NameEn).SingleAsync();

        return Refusal.Conflict($"That Plan is for {name}. It can only be chosen there.");
    }

    private async Task<ChosenPlan> Chosen(Plan plan)
    {
        var people = await db.PlanPeople.Where(p => p.PlanId == plan.Id).OrderBy(p => p.JoinedAt).ThenBy(p => p.Id).ToListAsync();
        var ids = people.SelectMany(p => p.Picks).Select(p => p.MenuItemId).Distinct().ToList();
        var names = await db.MenuItems.Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Name);
        var onMenu = await menu.Check(
            people.SelectMany(p => p.Picks.Select(pick => (PickedBy: p.Name, Pick: pick))).ToList(),
            l => l.Pick.MenuItemId,
            l => l.Pick.OptionIds);

        var lines = new List<ChosenLine>();
        var prices = new List<PriceChange>();
        var removed = new List<RemovedPick>();
        foreach (var checkedPick in onMenu)
        {
            var (pickedBy, pick) = checkedPick.Line;
            switch (checkedPick)
            {
                case CheckedLine<(string, PlanPick)>.NotOnMenu:
                    var name = names.GetValueOrDefault(pick.MenuItemId) ?? Bilingual.None;
                    removed.Add(new RemovedPick(name, pickedBy, RemovedBecause.NotOnMenu));
                    break;

                case CheckedLine<(string, PlanPick)>.OptionsChanged { Item: var item }:
                    removed.Add(new RemovedPick(item.Item.Name, pickedBy, RemovedBecause.OptionsChanged));
                    break;

                case CheckedLine<(string, PlanPick)>.Priced { Item: var item, Picked: var picked }:
                    var line = new ChosenLine(
                        pick,
                        pickedBy,
                        item.Item.Name,
                        picked.UnitPricePoisha,
                        item.SoldOut ? NotOrderableNow.SoldOut
                            : item.AvailableFrom is not null ? NotOrderableNow.OutsideServingHours
                            : null,
                        item.AvailableFrom);
                    lines.Add(line);

                    // One dish picked by several people at the same price changed once.
                    var change = new PriceChange(item.Item.Name, pick.PickedPricePoisha ?? picked.UnitPricePoisha, picked.UnitPricePoisha);
                    if (change.WasPoisha != change.NowPoisha && !prices.Contains(change))
                    {
                        prices.Add(change);
                    }

                    break;
            }
        }

        return new ChosenPlan(plan, lines, new PlanChanges(prices, [.. lines.Where(l => l.NotOrderable is not null)], removed));
    }
}

/// <summary>What a Guest typed or pasted in the one box: a Plan link (or its key), or a Plan Code.</summary>
internal abstract record PlanText
{
    public sealed record Key(string Value) : PlanText;

    public sealed record Code(string Value) : PlanText;

    public sealed record Neither : PlanText;

    /// <summary>
    /// A link has its key after "/p/"; a Plan Code is read whatever its case, spaces or dashes, so it can be read out.
    /// </summary>
    public static PlanText Read(string? text)
    {
        text = text?.Trim() ?? "";
        var at = text.LastIndexOf("/p/", StringComparison.Ordinal);
        if (at >= 0)
        {
            var key = text[(at + 3)..].Split('?', '#', '/')[0];

            return key.Length == Plan.KeyLength ? new Key(Uri.UnescapeDataString(key)) : new Neither();
        }

        if (text.Length == Plan.KeyLength && !text.Contains(' '))
        {
            return new Key(text);
        }

        var code = new string([.. text.Where(c => c is not (' ' or '-')).Select(char.ToUpperInvariant)]);

        return code.Length == Plan.CodeLength && code.All(Plan.CodeAlphabet.Contains) ? new Code(code) : new Neither();
    }
}
