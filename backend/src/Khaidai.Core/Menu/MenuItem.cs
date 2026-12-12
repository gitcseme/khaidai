using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

/// <summary>One orderable dish or drink, in exactly one Category.</summary>
public sealed class MenuItem : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public Guid CategoryId { get; set; }

    /// <summary>In at least one language.</summary>
    public required Bilingual Name { get; set; }

    public Bilingual ShortDescription { get; set; } = Bilingual.None;

    public Bilingual LongDescription { get; set; } = Bilingual.None;

    public Bilingual Ingredients { get; set; } = Bilingual.None;

    /// <summary>Entered in whole taka; stored in poisha like all money.</summary>
    public long PricePoisha { get; set; }

    /// <summary>How many people it serves: N when equal to <see cref="ServesMax"/>, else a range; null when unsaid.</summary>
    public int? ServesMin { get; set; }

    public int? ServesMax { get; set; }

    /// <summary>A draft, or taken off the Menu for now: Guests never see it, nor can they order it.</summary>
    public bool Hidden { get; set; }

    /// <summary>Where it comes within its Category; the Menu editor orders Menu Items by dragging.</summary>
    public int Position { get; set; }

    /// <summary>What it is or contains, from the fixed list.</summary>
    public MenuItemTags Tags { get; set; }

    /// <summary>From 0, not spicy, to <see cref="MenuItemTagList.MaxSpiceLevel"/>; null when unsaid.</summary>
    public int? SpiceLevel { get; set; }

    /// <summary>Chosen by a Manager to highlight to Guests; at most <see cref="MenuEditor.MaxRecommended"/> are.</summary>
    public bool Recommended { get; set; }

    /// <summary>
    /// Its place, from 1, among the Restaurant's Popular Menu Items as <see cref="RecalculatePopular"/> last worked
    /// them out; null when it isn't Popular.
    /// </summary>
    public int? PopularRank { get; set; }

    public bool Popular => PopularRank is not null;

    /// <summary>
    /// Sold Out until then: the Restaurant's next business-day cut-off after it was marked, when Sold Out resets by
    /// itself. Null, or a time gone by, when it isn't Sold Out.
    /// </summary>
    public DateTimeOffset? SoldOutUntil { get; set; }

    public bool IsSoldOut(DateTimeOffset now) => SoldOutUntil > now;

    /// <summary>The questions a Guest answers about it, in order; read with the Menu Item wherever it is shown.</summary>
    public List<OptionGroup> OptionGroups { get; set; } = [];

    /// <summary>Its photos, in order: the first is its thumbnail on the Menu. Read with the Menu, not when ordering.</summary>
    public List<MenuItemPhoto> Photos { get; set; } = [];

    /// <summary>Its one video, if it has one. Read with the Menu, not when ordering.</summary>
    public MenuItemVideo? Video { get; set; }

    /// <summary>
    /// This Menu Item with these Options picked, read with its Option Groups: the Options in Menu order, and the
    /// price of one (its own plus what the Options add).
    /// </summary>
    public Outcome<PickedItem> Pick(IReadOnlyCollection<Guid> optionIds)
    {
        var name = Name.Display;

        if (optionIds.Distinct().Count() != optionIds.Count)
        {
            return Refusal.Invalid($"An Option is picked twice for {name}.");
        }

        var picked = OptionGroups
            .SelectMany(g => g.Options)
            .Where(o => optionIds.Contains(o.Id))
            .ToList();

        // An Option the Guest's Menu still showed may have been removed since.
        if (picked.Count != optionIds.Count)
        {
            return Refusal.Invalid($"{name} has no such Option. Reload the Menu and try again.");
        }

        foreach (var group in OptionGroups)
        {
            var picks = group.Options.Count(o => optionIds.Contains(o.Id));

            if (group.Required && picks == 0)
            {
                return Refusal.Invalid($"Pick a {group.Name.Display} for {name}.");
            }

            if (picks > group.MostPicks)
            {
                return Refusal.Invalid(group.PickSeveral
                    ? $"Pick at most {group.MostPicks} {group.Name.Display} for {name}."
                    : $"Pick one {group.Name.Display} for {name}.");
            }
        }

        return new PickedItem(this, picked, PricePoisha + picked.Sum(o => o.PriceAdditionPoisha));
    }
}

/// <summary>A Menu Item with the Options a Guest picked, and what one of it costs.</summary>
public sealed record PickedItem(MenuItem Item, IReadOnlyList<Option> Options, long UnitPricePoisha);
