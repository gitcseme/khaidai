using Khaidai.Core.Menu;

namespace Khaidai.Core.Ordering;

/// <summary>
/// A line a Guest picked, a Menu Item with Options, as it stands on the Menu as Guests see it now: priced, gone from
/// the Menu, or with Options that no longer fit it. <see cref="Item"/> says whether it can be ordered now.
/// </summary>
public abstract record CheckedLine<T>(T Line)
{
    /// <summary>The Menu Item as Guests see it now; null once it is gone from the Menu.</summary>
    public abstract GuestItem? Item { get; }

    /// <summary>
    /// On the Menu with Options that fit it: <see cref="Picked"/> has today's price of one and the Options in Menu
    /// order. It may still be Sold Out or outside its Serving Hours: <see cref="GuestItem.CanOrder"/>.
    /// </summary>
    public sealed record Priced(T Line, GuestItem On, PickedItem Picked) : CheckedLine<T>(Line)
    {
        public override GuestItem Item => On;
    }

    /// <summary>Not on the Menu: the Restaurant Hid it, or it never was on this Restaurant's Menu.</summary>
    public sealed record NotOnMenu(T Line) : CheckedLine<T>(Line)
    {
        public override GuestItem? Item => null;
    }

    /// <summary>On the Menu, but the Options picked no longer fit it; <paramref name="Why"/> says how.</summary>
    public sealed record OptionsChanged(T Line, GuestItem On, Refusal Why) : CheckedLine<T>(Line)
    {
        public override GuestItem Item => On;
    }

    /// <summary>
    /// Why it can't be picked at all now, whenever it is for: gone from the Menu, or its Options don't fit; null when
    /// it can, also while it is Sold Out or outside its Serving Hours.
    /// </summary>
    public Refusal? WhyNotPicked => this switch
    {
        NotOnMenu => LinesOnMenu.NotOnTheMenu,
        OptionsChanged changed => changed.Why,
        _ => null,
    };
}

/// <summary>
/// Lines Guests pick, in a Cart, a Round or a Plan, checked against the Menu as Guests see it now, read once per
/// check; and the limits on how many lines, and how much of each, a Guest picks, whatever is on the Menu. Which Menu
/// Items Guests can order now is <see cref="OrderableMenu"/>'s rule and which Options fit is
/// <see cref="MenuItem.Pick"/>'s: each caller only says what the result means in its own words. The unit of work is
/// scoped to the Restaurant already.
/// </summary>
public sealed class LinesOnMenu(OrderableMenu menu)
{
    /// <summary>The lowest quantity of a line, wherever it is picked.</summary>
    public const int MinQuantity = 1;

    /// <summary>The highest quantity a Guest picks on one line: in a Round they send, or in a Plan.</summary>
    public const int MaxQuantityPerLine = 20;

    /// <summary>The most lines a Guest sends in one Round. Staff, sending for Guests, aren't held to it.</summary>
    public const int MaxLinesPerRound = 30;

    /// <summary>The most lines one person picks in a Plan.</summary>
    public const int MaxLinesPerPlanPerson = 30;

    /// <summary>The limits' names in a refusal, so the Guest app says them in the Guest's own words.</summary>
    public const string LinesPerRoundLimit = "LinesPerRound";

    public const string QuantityPerLineLimit = "QuantityPerLine";

    internal static readonly Refusal NotOnTheMenu = Refusal.Invalid("A line is not on this Restaurant's Menu.");

    private static readonly Refusal NoQuantity =
        Refusal.Invalid($"Every line needs a quantity of at least {MinQuantity}.");

    private static readonly string TooMuchOnALine = $"A line has a quantity of at most {MaxQuantityPerLine}.";

    /// <summary>
    /// Each line, in the order given, as it stands on the Menu now; the Menu is read once for them all.
    /// </summary>
    public async Task<IReadOnlyList<CheckedLine<T>>> Check<T>(
        IReadOnlyList<T> lines,
        Func<T, Guid> menuItemId,
        Func<T, IReadOnlyCollection<Guid>> optionIds)
    {
        var shown = await menu.AsGuestsSeeNow(lines.Select(menuItemId).Distinct().ToList());

        return lines
            .Select(line =>
            {
                if (!shown.TryGetValue(menuItemId(line), out var item))
                {
                    return (CheckedLine<T>)new CheckedLine<T>.NotOnMenu(line);
                }

                return item.Item.Pick(optionIds(line)) switch
                {
                    Outcome<PickedItem>.Done { Value: var picked } => new CheckedLine<T>.Priced(line, item, picked),
                    Outcome<PickedItem>.Refused { Refusal: var why } => new CheckedLine<T>.OptionsChanged(line, item, why),
                    _ => throw new InvalidOperationException(),
                };
            })
            .ToList();
    }

    /// <summary>
    /// Why these lines can't be sent to the Kitchen now; null when every one can. A line gone from the Menu is said
    /// first, then one that can't be ordered now (Sold Out, outside its Serving Hours), then Options that don't fit.
    /// </summary>
    public static Refusal? WhyNotSend<T>(IReadOnlyList<CheckedLine<T>> lines) =>
        lines.Any(l => l is CheckedLine<T>.NotOnMenu) ? NotOnTheMenu
        : lines.FirstOrDefault(l => l.Item is { CanOrder: false })?.Item is { } notNow ? Refusal.Invalid(notNow.WhyNot!)
        : lines.Select(l => l.WhyNotPicked).FirstOrDefault(why => why is not null);

    /// <summary>Why lines of these quantities can't be in a Cart, a Round or a Plan; null when they can.</summary>
    public static Refusal? WhyNotQuantities(IEnumerable<int> quantities) =>
        quantities.Any(q => q < MinQuantity) ? NoQuantity : null;

    /// <summary>
    /// Why a Guest can't send these many lines of these quantities as one Round, so no phone floods the Kitchen;
    /// null when they can.
    /// </summary>
    public static Refusal? WhyNotRoundFromGuest(int lines, IEnumerable<int> quantities) =>
        lines > MaxLinesPerRound
            ? Refusal.Invalid(
                $"A Round has at most {MaxLinesPerRound} lines. Send the rest in another Round.",
                LinesPerRoundLimit)
        : quantities.Any(q => q > MaxQuantityPerLine) ? Refusal.Invalid(TooMuchOnALine, QuantityPerLineLimit)
        : null;

    /// <summary>Why one person can't pick these many lines of these quantities in a Plan; null when they can.</summary>
    public static Refusal? WhyNotPlanPicks(int lines, IReadOnlyCollection<int> quantities) =>
        WhyNotQuantities(quantities)
        ?? (quantities.Any(q => q > MaxQuantityPerLine) ? Refusal.Invalid(TooMuchOnALine)
            : lines > MaxLinesPerPlanPerson ? Refusal.Invalid($"Pick at most {MaxLinesPerPlanPerson} lines.")
            : null);
}
