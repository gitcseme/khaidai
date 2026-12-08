using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Menu;

/// <summary>A Category with its Menu Items, in order.</summary>
public sealed record MenuSection(Category Category, IReadOnlyList<MenuItem> Items);

/// <summary>
/// The Menu as a Guest can order from it now. Whether a Menu Item can be ordered is decided here only: Hidden
/// today; Sold Out and Serving Hours next. Which Options a Guest may pick is the Menu Item's own rule
/// (<see cref="MenuItem.Pick"/>). The unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class OrderableMenu(KhaidaiDb db)
{
    /// <summary>Categories in order, each with its orderable Menu Items in order; a Category with none isn't listed.</summary>
    public async Task<IReadOnlyList<MenuSection>> Sections()
    {
        var sections = await MenuSections.Load(db, Orderable);

        return sections.Where(s => s.Items.Count > 0).ToList();
    }

    /// <summary>The orderable Menu Items among these ids; an id missing from the answer can't be ordered now.</summary>
    public async Task<IReadOnlyDictionary<Guid, MenuItem>> Find(IReadOnlyCollection<Guid> ids) =>
        await Orderable.WithOptionGroups().Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id);

    private IQueryable<MenuItem> Orderable => db.MenuItems.Where(m => !m.Hidden);
}

/// <summary>The Menu read by position, for whoever decides which Menu Items to show.</summary>
internal static class MenuSections
{
    /// <summary>Every Category by position, each with these Menu Items of it by position.</summary>
    public static async Task<IReadOnlyList<MenuSection>> Load(KhaidaiDb db, IQueryable<MenuItem> items)
    {
        var categories = await db.Categories.OrderBy(c => c.Position).ToListAsync();
        var itemsByCategory = (await items.WithOptionGroups().OrderBy(m => m.Position).ToListAsync())
            .ToLookup(m => m.CategoryId);

        return categories.Select(c => new MenuSection(c, itemsByCategory[c.Id].ToList())).ToList();
    }

    /// <summary>The Menu Items with their Option Groups and Options, each in order.</summary>
    public static IQueryable<MenuItem> WithOptionGroups(this IQueryable<MenuItem> items) =>
        items
            .Include(m => m.OptionGroups.OrderBy(g => g.Position))
            .ThenInclude(g => g.Options.OrderBy(o => o.Position))
            .AsSplitQuery();
}
