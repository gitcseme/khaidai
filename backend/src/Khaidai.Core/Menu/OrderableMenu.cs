using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Menu;

/// <summary>A Category with its Menu Items, in order.</summary>
public sealed record MenuSection(Category Category, IReadOnlyList<MenuItem> Items);

/// <summary>A Category of the Menu as Guests see it now, with its Menu Items in order.</summary>
public sealed record GuestSection(Category Category, IReadOnlyList<GuestItem> Items);

/// <summary>
/// A Menu Item as Guests see it now. <paramref name="SoldOut"/>: Sold Out for the rest of the business day.
/// <paramref name="AvailableFrom"/>: outside its Category's Serving Hours, the local time they start again.
/// </summary>
public sealed record GuestItem(MenuItem Item, bool SoldOut, TimeOnly? AvailableFrom)
{
    /// <summary>Whether a Guest at the Table can add it to a Round now.</summary>
    public bool CanOrder => !SoldOut && AvailableFrom is null;

    /// <summary>Why a Guest at the Table can't order it now, in words for people; null when they can.</summary>
    public string? WhyNot =>
        SoldOut ? $"{Item.Name.Display} is sold out today."
        : AvailableFrom is { } from ? $"{Item.Name.Display} is available from {ServingHours.Clock(from)}."
        : null;
}

/// <summary>
/// The Menu as a Guest can order from it now. Whether a Menu Item can be ordered is decided here only: Hidden ones
/// never show; Sold Out ones, and those outside their Category's Serving Hours, show but can't be ordered. Which
/// Options a Guest may pick is the Menu Item's own rule (<see cref="MenuItem.Pick"/>). The unit of work is scoped
/// to the Restaurant already.
/// </summary>
public sealed class OrderableMenu(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>Categories in order, each with its shown Menu Items in order; a Category with none isn't listed.</summary>
    public async Task<IReadOnlyList<GuestSection>> Sections()
    {
        var now = clock.GetUtcNow();
        var sections = await MenuSections.Load(db, Shown);

        return sections
            .Where(s => s.Items.Count > 0)
            .Select(s => new GuestSection(s.Category, s.Items.Select(i => AsGuestSees(i, s.Category, now)).ToList()))
            .ToList();
    }

    /// <summary>
    /// The Menu Items with these ids, with their Option Groups, if a Guest at the Table can order every one of them
    /// now; otherwise why not.
    /// </summary>
    public async Task<Outcome<IReadOnlyDictionary<Guid, MenuItem>>> FindOrderable(IReadOnlyCollection<Guid> ids)
    {
        var items = await AsGuestsSeeNow(ids);
        if (items.Count != ids.Distinct().Count())
        {
            return Refusal.Invalid("A line is not on this Restaurant's Menu.");
        }

        if (items.Values.FirstOrDefault(i => !i.CanOrder) is { } not)
        {
            return Refusal.Invalid(not.WhyNot!);
        }

        return items.Values.ToDictionary(i => i.Item.Id, i => i.Item);
    }

    /// <summary>
    /// Each of the Menu Items with these ids as Guests see it now, with its Option Groups; one that isn't shown
    /// (Hidden, or not on the Menu) is left out.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, GuestItem>> AsGuestsSeeNow(IReadOnlyCollection<Guid> ids)
    {
        var now = clock.GetUtcNow();
        var items = await Shown.WithOptionGroups().Where(m => ids.Contains(m.Id)).ToListAsync();

        var categoryIds = items.Select(i => i.CategoryId).Distinct().ToList();
        var categories = await db.Categories.Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);

        return items.ToDictionary(i => i.Id, i => AsGuestSees(i, categories[i.CategoryId], now));
    }

    private IQueryable<MenuItem> Shown => ShownIn(db);

    /// <summary>The Menu Items Guests see: every one but the Hidden ones.</summary>
    internal static IQueryable<MenuItem> ShownIn(KhaidaiDb db) => db.MenuItems.Where(m => !m.Hidden);

    private static GuestItem AsGuestSees(MenuItem item, Category category, DateTimeOffset now) => new(
        item,
        item.IsSoldOut(now),
        category.ServingHours is { } hours && !hours.Serves(Restaurant.LocalTime(now)) ? hours.From : null);
}

/// <summary>The Menu read by position, for whoever decides which Menu Items to show.</summary>
internal static class MenuSections
{
    /// <summary>Every Category by position, each with these Menu Items of it by position.</summary>
    public static async Task<IReadOnlyList<MenuSection>> Load(KhaidaiDb db, IQueryable<MenuItem> items)
    {
        var categories = await db.Categories.OrderBy(c => c.Position).ToListAsync();
        var itemsByCategory = (await items.WithOptionGroups().WithMedia().OrderBy(m => m.Position).ToListAsync())
            .ToLookup(m => m.CategoryId);

        return categories.Select(c => new MenuSection(c, itemsByCategory[c.Id].ToList())).ToList();
    }

    /// <summary>The Menu Items with their Option Groups and Options, each in order.</summary>
    public static IQueryable<MenuItem> WithOptionGroups(this IQueryable<MenuItem> items) =>
        items
            .Include(m => m.OptionGroups.OrderBy(g => g.Position))
            .ThenInclude(g => g.Options.OrderBy(o => o.Position))
            .AsSplitQuery();

    /// <summary>The Menu Items with their photos, in order, and their video.</summary>
    public static IQueryable<MenuItem> WithMedia(this IQueryable<MenuItem> items) =>
        items.Include(m => m.Photos.OrderBy(p => p.Position)).Include(m => m.Video).AsSplitQuery();
}
