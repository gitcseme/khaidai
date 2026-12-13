using Khaidai.Core.Billing;
using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Khaidai.Core.Ordering;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Planning;

/// <summary>
/// A Plan as a phone sees it: everyone's picks at today's prices, this phone's person first, and one Estimated Bill
/// for the whole Plan. <paramref name="Me"/> is this phone's display name, null while it hasn't joined.
/// </summary>
public sealed record PlanView(
    Plan Plan,
    Restaurant Restaurant,
    string? Me,
    IReadOnlyList<PlanPersonView> People,
    Bill EstimatedBill);

/// <param name="TotalPoisha">The plain sum of their picks still on the Menu, without VAT or service charge.</param>
public sealed record PlanPersonView(PlanPerson Person, bool Mine, IReadOnlyList<PlanLineView> Lines, long TotalPoisha);

/// <summary>
/// A pick priced at today's prices. <paramref name="OnMenu"/> is false once the Menu Item is no longer shown or its
/// Options no longer fit it; then it is priced at nothing and left out of the Estimated Bill.
/// </summary>
public sealed record PlanLineView(
    PlanPick Pick,
    Bilingual Name,
    IReadOnlyList<Bilingual> Options,
    long UnitPricePoisha,
    bool OnMenu)
{
    public long TotalPoisha => UnitPricePoisha * Pick.Quantity;
}

/// <summary>Someone joined the Plan or changed their picks.</summary>
public sealed record PlanChanged(Guid PlanId) : Happening;

/// <summary>
/// Plans made from a distance: started from a Restaurant's public page, shared by link, picked by everyone with it.
/// Changes save themselves and the last one wins; each one gives the Plan another <see cref="Plan.Lifetime"/>. The
/// unit of work is scoped to the Plan's Restaurant already.
/// </summary>
public sealed class Plans(KhaidaiDb db, LinesOnMenu menu, IHappenings happenings, TimeProvider clock)
{
    /// <summary>The most people picking in one Plan, so a leaked link can't be flooded.</summary>
    public const int MaxPeople = 20;

    /// <summary>The limit's name in a refusal, so the Guest app says it in the Guest's own words.</summary>
    public const string PeoplePerPlanLimit = "PeoplePerPlan";

    private const int MaxSaveAttempts = 5;

    private static readonly Refusal NoPlanName = Refusal.Invalid("Give the Plan a name.");

    private static readonly Refusal LongPlanName =
        Refusal.Invalid($"A Plan's name has at most {Plan.MaxNameLength} characters.");

    private static readonly Refusal NoName = Refusal.Invalid("Tell your friends your name.");

    private static readonly Refusal LongName =
        Refusal.Invalid($"A name has at most {PlanPerson.MaxNameLength} characters.");

    private static readonly Refusal Full = Refusal.Conflict(
        $"A Plan has at most {MaxPeople} people, and this one is full.",
        PeoplePerPlanLimit);

    private static readonly Refusal NotJoined = Refusal.NotAllowed("Join the Plan first.");

    /// <summary>
    /// Starts a Plan at the Restaurant, with the phone's Guest as its first person and their first picks, such as the
    /// dish whose "+ Plan" started it, all at once; the Plan gets a new key and a
    /// Plan Code no other Plan of the Restaurant has.
    /// </summary>
    public async Task<Outcome<PlanView>> Start(string deviceToken, string? name, string? starterName, IReadOnlyList<PlanPick> picks)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return NoPlanName;
        }

        if (name.Length > Plan.MaxNameLength)
        {
            return LongPlanName;
        }

        if (WhyNotName(ref starterName) is { } badName)
        {
            return badName;
        }

        var (onMenu, badPicks) = await Checked(picks);
        if (badPicks is not null)
        {
            return badPicks;
        }

        var now = clock.GetUtcNow();
        var firstPicks = Copies(onMenu, []);
        for (var attempt = 1; ; attempt++)
        {
            var plan = new Plan
            {
                Id = Guid.CreateVersion7(),
                RestaurantId = db.RestaurantId,
                Key = Plan.NewKey(),
                Code = await UnusedCode(),
                Name = name!,
                StartedAt = now,
                ChangedAt = now,
            };
            var person = new PlanPerson
            {
                Id = Guid.CreateVersion7(),
                RestaurantId = db.RestaurantId,
                PlanId = plan.Id,
                DeviceToken = deviceToken,
                Name = starterName!,
                Picks = [.. firstPicks],
                JoinedAt = now,
            };
            db.AddRange(plan, person);

            try
            {
                await db.SaveChangesAsync();
                await Remember(plan, deviceToken);

                return await View(plan.Key, deviceToken);
            }
            catch (DbUpdateException e) when (e.UniqueViolation() is not null && attempt < MaxSaveAttempts)
            {
                // Another Plan took the same code at the same moment: try another.
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>The Plan with this key as this phone sees it; not found once it has been deleted.</summary>
    public async Task<Outcome<PlanView>> View(string key, string deviceToken)
    {
        if (await Find(key) is not { } plan)
        {
            return Refusal.NotFound();
        }

        var restaurant = await db.Restaurants.SingleAsync(r => r.Id == db.RestaurantId);
        var people = await db.PlanPeople.Where(p => p.PlanId == plan.Id).OrderBy(p => p.JoinedAt).ThenBy(p => p.Id).ToListAsync();
        var me = people.SingleOrDefault(p => p.DeviceToken == deviceToken);

        var onMenu = (await menu.Check(
                people.SelectMany(p => p.Picks.Select(pick => (Person: p, Pick: pick))).ToList(),
                l => l.Pick.MenuItemId,
                l => l.Pick.OptionIds))
            .ToLookup(l => l.Line.Person);
        var ids = people.SelectMany(p => p.Picks).Select(l => l.MenuItemId).Distinct().ToList();
        var names = await db.MenuItems.Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Name);

        var rules = BillRules.Of(restaurant);
        var billLines = new List<BillLine>();
        var views = new List<PlanPersonView>();
        foreach (var person in people.OrderBy(p => p == me ? 0 : 1))
        {
            var lines = onMenu[person]
                .Select(l => Priced(l.Line.Pick, (l as CheckedLine<(PlanPerson Person, PlanPick Pick)>.Priced)?.Picked, names))
                .ToList();
            billLines.AddRange(lines
                .Where(l => l.OnMenu)
                .Select(l => BillLine.Of(l.Name, l.Options, l.Pick.Quantity, l.UnitPricePoisha, rules)));
            views.Add(new PlanPersonView(person, person == me, lines, lines.Sum(l => l.TotalPoisha)));
        }

        return new PlanView(plan, restaurant, me?.Name, views, Bill.OfLines(billLines, rules));
    }

    /// <summary>
    /// Joins the phone to the Plan under the display name its Guest picked; joining again only changes the name. A
    /// Plan holds at most <see cref="MaxPeople"/> people.
    /// </summary>
    public async Task<Outcome<PlanView>> Join(string key, string deviceToken, string? name)
    {
        if (WhyNotName(ref name) is { } badName)
        {
            return badName;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await LockedPlan(key) is not { } plan)
        {
            return Refusal.NotFound();
        }

        var now = clock.GetUtcNow();
        var person = await db.PlanPeople.SingleOrDefaultAsync(p => p.PlanId == plan.Id && p.DeviceToken == deviceToken);
        if (person is not null)
        {
            person.Name = name!;
        }
        else if (await db.PlanPeople.CountAsync(p => p.PlanId == plan.Id) >= MaxPeople)
        {
            return Full;
        }
        else
        {
            db.PlanPeople.Add(new PlanPerson
            {
                Id = Guid.CreateVersion7(),
                RestaurantId = db.RestaurantId,
                PlanId = plan.Id,
                DeviceToken = deviceToken,
                Name = name!,
                JoinedAt = now,
            });
        }

        plan.ChangedAt = now;
        await db.SaveChangesAsync();
        await Remember(plan, deviceToken);
        await transaction.CommitAsync();

        return await Changed(await View(key, deviceToken));
    }

    /// <summary>
    /// The phone's picks become these lines, replacing what it picked before: the last change wins. Any Menu Item
    /// Guests see can be picked, also one outside its Serving Hours or Sold Out today, for the day of the visit.
    /// </summary>
    public async Task<Outcome<PlanView>> ChangePicks(string key, string deviceToken, IReadOnlyList<PlanPick> picks)
    {
        var (onMenu, badPicks) = await Checked(picks);
        if (badPicks is not null)
        {
            return badPicks;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await LockedPlan(key) is not { } plan)
        {
            return Refusal.NotFound();
        }

        var person = await db.PlanPeople.SingleOrDefaultAsync(p => p.PlanId == plan.Id && p.DeviceToken == deviceToken);
        if (person is null)
        {
            return NotJoined;
        }

        person.Picks = Copies(onMenu, person.Picks);
        plan.ChangedAt = clock.GetUtcNow();
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return await Changed(await View(key, deviceToken));
    }

    /// <summary>Once saved and read back, everyone on the Plan's screen hears it changed.</summary>
    private async Task<Outcome<PlanView>> Changed(Outcome<PlanView> view)
    {
        if (view is Outcome<PlanView>.Done { Value: var changed })
        {
            await happenings.Tell(new PlanChanged(changed.Plan.Id));
        }

        return view;
    }

    /// <summary>The Plan with this key, until <see cref="DeleteExpiredPlans"/> deletes it.</summary>
    public Task<Plan?> Find(string key) => db.Plans.SingleOrDefaultAsync(p => p.Key == key);

    /// <summary>
    /// The Plan opened by its link, as this phone sees it; the phone remembers it, so "Choose Plan" lists it at the
    /// Plan's Restaurant.
    /// </summary>
    public async Task<Outcome<PlanView>> Open(string key, string deviceToken)
    {
        if (await Find(key) is not { } plan)
        {
            return Refusal.NotFound();
        }

        await Remember(plan, deviceToken);

        return await View(key, deviceToken);
    }

    /// <summary>The phone opened the Plan now; opening it again only moves it up the phone's list.</summary>
    public async Task Remember(Plan plan, string deviceToken) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "PlanOpenings" ("Id", "RestaurantId", "PlanId", "DeviceToken", "OpenedAt")
            VALUES ({Guid.CreateVersion7()}, {plan.RestaurantId}, {plan.Id}, {deviceToken}, {clock.GetUtcNow()})
            ON CONFLICT ("PlanId", "DeviceToken") DO UPDATE SET "OpenedAt" = EXCLUDED."OpenedAt"
            """);

    private Task<Plan?> LockedPlan(string key) => db.Plans.LockSingleOrDefault(p => p.Key, key);

    /// <summary>A Plan Code no Plan of the Restaurant has now; a unique index settles two Plans started at once.</summary>
    private async Task<string> UnusedCode()
    {
        while (true)
        {
            var code = Plan.NewCode();
            if (!await db.Plans.AnyAsync(p => p.Code == code))
            {
                return code;
            }
        }
    }

    private static Refusal? WhyNotName(ref string? name)
    {
        name = name?.Trim();

        return string.IsNullOrEmpty(name) ? NoName
            : name.Length > PlanPerson.MaxNameLength ? LongName
            : null;
    }

    /// <summary>
    /// The picks checked against the Menu now, with why a person can't pick them; null when they can. Any Menu Item
    /// Guests see can be picked with Options that fit it, also one Sold Out today or outside its Serving Hours.
    /// </summary>
    private async Task<(IReadOnlyList<CheckedLine<PlanPick>> OnMenu, Refusal? WhyNot)> Checked(IReadOnlyList<PlanPick> picks)
    {
        if (LinesOnMenu.WhyNotPlanPicks(picks.Count, picks.Select(p => p.Quantity).ToList()) is { } overLimit)
        {
            return ([], overLimit);
        }

        var onMenu = await menu.Check(picks, p => p.MenuItemId, p => p.OptionIds);

        return (onMenu, onMenu.Select(l => l.WhyNotPicked).FirstOrDefault(why => why is not null));
    }

    /// <summary>
    /// The checked picks as the person's own, so nothing else holds on to them, each with the price it was picked at:
    /// a dish they had picked before keeps its price from then, a new one gets today's.
    /// </summary>
    private static List<PlanPick> Copies(IReadOnlyList<CheckedLine<PlanPick>> picks, IReadOnlyList<PlanPick> before) =>
        picks
            .Select(p => p.Line with
            {
                OptionIds = p.Line.OptionIds.ToList(),
                PickedPricePoisha = before.FirstOrDefault(b => b.SameDishAs(p.Line))?.PickedPricePoisha
                    ?? (p as CheckedLine<PlanPick>.Priced)?.Picked.UnitPricePoisha,
            })
            .ToList();

    /// <summary>The pick at today's price; with none, picked no more: it is gone from the Menu or its Options changed.</summary>
    private static PlanLineView Priced(PlanPick pick, PickedItem? picked, IReadOnlyDictionary<Guid, Bilingual> names)
    {
        var name = names.GetValueOrDefault(pick.MenuItemId) ?? Bilingual.None;

        return picked is not null
            ? new PlanLineView(pick, name, picked.Options.Select(o => o.Name).ToList(), picked.UnitPricePoisha, OnMenu: true)
            : new PlanLineView(pick, name, [], 0, OnMenu: false);
    }
}
