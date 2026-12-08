namespace Khaidai.Core.Menu;

/// <summary>What a Menu Item is or contains, from the fixed list Guests filter by and look out for.</summary>
[Flags]
public enum MenuItemTags
{
    None = 0,
    Vegetarian = 1,
    ContainsBeef = 2,
    ContainsSeafood = 4,
    ContainsNuts = 8,
}

/// <summary>The fixed list of tags, as the API spells them, and the spice level that goes with them.</summary>
public static class MenuItemTagList
{
    /// <summary>From 0, not spicy, to 3, very spicy.</summary>
    public const int MaxSpiceLevel = 3;

    /// <summary>Every tag on the list, in the order Guests see them.</summary>
    public static readonly IReadOnlyList<MenuItemTags> All =
    [
        MenuItemTags.Vegetarian,
        MenuItemTags.ContainsBeef,
        MenuItemTags.ContainsSeafood,
        MenuItemTags.ContainsNuts,
    ];

    /// <summary>What to say when a tag isn't on the list.</summary>
    public static readonly string Expected =
        $"A tag is one of {string.Join(", ", All.Select(t => t.Name()))}, each at most once.";

    /// <summary>How the API spells a tag: "Vegetarian", "ContainsBeef"…</summary>
    public static string Name(this MenuItemTags tag) => tag.ToString();

    /// <summary>The tags of a Menu Item, each spelled once, in list order.</summary>
    public static IReadOnlyList<string> Names(this MenuItemTags tags) =>
        All.Where(t => tags.HasFlag(t)).Select(Name).ToList();

    /// <summary>The tags these names spell, or null when one isn't on the list or comes twice.</summary>
    public static MenuItemTags? Parse(IReadOnlyCollection<string> names)
    {
        if (names.Distinct().Count() != names.Count)
        {
            return null;
        }

        var tags = MenuItemTags.None;
        foreach (var name in names)
        {
            if (All.FirstOrDefault(t => t.Name() == name) is not (var tag and not MenuItemTags.None))
            {
                return null;
            }

            tags |= tag;
        }

        return tags;
    }
}
