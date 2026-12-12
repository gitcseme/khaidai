using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Tenancy;

/// <summary>
/// A Restaurant the finder found, with the Area it is in, if any, and its top Popular Menu Item, if it has one.
/// </summary>
public sealed record FoundRestaurant(Restaurant Restaurant, Area? Area, Bilingual? TopPopularMenuItem);

/// <summary>
/// The Restaurant finder: Guests find a Restaurant before their visit by its name, in Bangla or English, in one
/// Area or all of them. Restaurants aren't Restaurant-owned rows, so it works across all of them, unscoped.
/// </summary>
public sealed class RestaurantFinder(KhaidaiDb db)
{
    /// <summary>The most results the finder shows at once; a longer list asks for a better search.</summary>
    public const int MaxResults = 50;

    /// <summary>A longer search is cut to this length: no Restaurant's name is longer.</summary>
    public const int MaxQueryLength = RestaurantProfile.MaxNameLength;

    /// <summary>
    /// How closely a search must match part of a name to find it: "kabob" finds Star Kabab, "kacchi" doesn't.
    /// </summary>
    public const float MinWordSimilarity = 0.4f;

    /// <summary>
    /// The Restaurants whose name, in either language, holds <paramref name="query"/> or is like it, best match
    /// first; with no query, all of them by name. With an Area, only those in it.
    /// </summary>
    public async Task<IReadOnlyList<FoundRestaurant>> Search(string? query, Guid? areaId)
    {
        var restaurants = db.Restaurants.Where(Restaurant.IsOpenToGuests).Where(r => r.ListedInFinder);
        if (areaId is not null)
        {
            restaurants = restaurants.Where(r => r.AreaId == areaId);
        }

        var search = query?.Trim() is { Length: > 0 } trimmed
            ? trimmed[..Math.Min(trimmed.Length, MaxQueryLength)]
            : null;
        IQueryable<Restaurant> ordered;
        if (search is null)
        {
            ordered = restaurants.OrderBy(r => r.NameEn);
        }
        else
        {
            var pattern = $"%{EscapeLike(search)}%";
            ordered = restaurants
                .Where(r => EF.Functions.ILike(r.NameEn, pattern, @"\")
                    || EF.Functions.ILike(r.NameBn, pattern, @"\")
                    || Trigrams.WordSimilarity(search, r.NameEn) >= MinWordSimilarity
                    || Trigrams.WordSimilarity(search, r.NameBn) >= MinWordSimilarity)
                .OrderByDescending(r => Math.Max(
                    Trigrams.WordSimilarity(search, r.NameEn),
                    Trigrams.WordSimilarity(search, r.NameBn)))
                .ThenBy(r => r.NameEn);
        }

        var found = await ordered
            .Take(MaxResults)
            .Select(r => new { Restaurant = r, Area = db.Areas.SingleOrDefault(a => a.Id == r.AreaId) })
            .ToListAsync();

        var ids = found.Select(f => f.Restaurant.Id).ToArray();
        var dishes = await db.Database
            .SqlQuery<TopPopularMenuItem>($"SELECT * FROM khaidai_top_popular_menu_items({ids})")
            .ToDictionaryAsync(d => d.RestaurantId);

        return found
            .Select(f => new FoundRestaurant(
                f.Restaurant,
                f.Area,
                dishes.TryGetValue(f.Restaurant.Id, out var dish) ? new Bilingual(dish.NameEn, dish.NameBn) : null))
            .ToList();
    }

    /// <summary>The query as plain text in a LIKE pattern: its own % and _ match only themselves.</summary>
    private static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}

/// <summary>A Restaurant's best-placed Popular Menu Item that isn't Hidden, as the database finds it across them.</summary>
internal sealed record TopPopularMenuItem(Guid RestaurantId, string? NameEn, string? NameBn);
