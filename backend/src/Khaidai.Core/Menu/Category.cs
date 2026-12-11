using System.Globalization;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Menu;

/// <summary>A named grouping of Menu Items within a Menu, such as starters or drinks.</summary>
public sealed class Category : Entity, IRestaurantOwned
{
    public Guid RestaurantId { get; set; }

    public required Bilingual Name { get; set; }

    /// <summary>Where it comes in the Menu; the Menu editor orders Categories by dragging.</summary>
    public int Position { get; set; }

    /// <summary>When its Menu Items can be ordered at the Table; null for all day.</summary>
    public ServingHours? ServingHours { get; set; }

    /// <summary>Its colour from <see cref="CategoryColours"/>: a Menu Item of it with no photo shows its initials on it.</summary>
    public string Colour { get; set; } = CategoryColours.All[0];
}

/// <summary>
/// The colours a Category can have, "#rrggbb", each dark enough for white initials. A new Category gets the next one
/// in turn, so neighbouring Categories differ; a Manager can pick another.
/// </summary>
public static class CategoryColours
{
    public static readonly IReadOnlyList<string> All =
        ["#d9480f", "#2b8a3e", "#1971c2", "#9c36b5", "#c92a2a", "#0c8599", "#5f3dc4", "#e67700"];

    /// <summary>The colour the Restaurant's next Category gets, after <paramref name="categories"/> others.</summary>
    public static string InTurn(int categories) => All[categories % All.Count];

    public static bool IsOne(string colour) => All.Contains(colour);
}

/// <summary>
/// The time window, in the Restaurant's local time, in which a Category's Menu Items can be ordered, such as
/// breakfast from 7:00 to 11:00. It starts at <paramref name="From"/> and ends just before <paramref name="Until"/>,
/// which may be past midnight (from 22:00 until 2:00).
/// </summary>
public sealed record ServingHours(TimeOnly From, TimeOnly Until)
{
    /// <summary>Whether its Menu Items can be ordered at this local time.</summary>
    public bool Serves(TimeOnly time) =>
        From < Until ? time >= From && time < Until : time >= From || time < Until;

    /// <summary>A time of day as the API and the Menu edit history spell it: "07:00".</summary>
    public static string Clock(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>What to say when a time of day isn't spelled as <see cref="ParseClock"/> reads it.</summary>
    public const string ExpectedClock = "Serving Hours start and end at a time of day such as 07:00 or 22:30.";

    /// <summary>The time of day "07:00" spells, or null when it spells none.</summary>
    public static TimeOnly? ParseClock(string? text) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;
}
