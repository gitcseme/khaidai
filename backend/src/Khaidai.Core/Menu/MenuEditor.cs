using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Menu;

/// <summary>A Menu Item as the Menu editor sends it, to add or to change.</summary>
public sealed record MenuItemDraft(
    Guid CategoryId,
    Bilingual Name,
    Bilingual ShortDescription,
    Bilingual LongDescription,
    Bilingual Ingredients,
    long PriceTaka,
    int? ServesMin,
    int? ServesMax,
    bool Hidden);

public sealed record EditorMenu(Language DefaultLanguage, IReadOnlyList<EditorCategory> Categories);

public sealed record EditorCategory(Category Category, IReadOnlyList<MenuItem> Items);

public abstract record MenuEditResult
{
    public sealed record Done<T>(T Value) : MenuEditResult;

    /// <summary>Saved, with nothing new to send back.</summary>
    public sealed record Saved : MenuEditResult;

    public sealed record NotFound : MenuEditResult;

    public sealed record Invalid(string Reason) : MenuEditResult;
}

/// <summary>
/// Managers build their Restaurant's Menu, and Khaidai Admin can do it on the Restaurant's behalf. The unit of
/// work is scoped to that Restaurant already.
/// </summary>
public sealed class MenuEditor(KhaidaiDb db, TimeProvider clock)
{
    public const int MaxNameLength = 80;
    public const int MaxShortDescriptionLength = 140;
    public const int MaxLongDescriptionLength = 1000;
    public const int MaxIngredientsLength = 500;
    public const long MaxPriceTaka = 1_000_000;
    public const int MaxServes = 50;

    /// <summary>The whole Menu, Hidden Menu Items included, Categories and Menu Items in order.</summary>
    public async Task<EditorMenu> Load()
    {
        var restaurant = await ScopedRestaurant();
        var categories = await db.Categories.OrderBy(c => c.Position).ToListAsync();
        var items = await db.MenuItems.OrderBy(m => m.Position).ToListAsync();

        return new EditorMenu(
            restaurant.DefaultLanguage,
            categories.Select(c => new EditorCategory(c, items.Where(m => m.CategoryId == c.Id).ToList())).ToList());
    }

    public async Task<MenuEditResult> AddCategory(Editor editor, Bilingual name)
    {
        name = Bilingual.Entered(name.En, name.Bn);
        if (WhyInvalidCategoryName(name) is { } reason)
        {
            return new MenuEditResult.Invalid(reason);
        }

        var category = new Category
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = db.RestaurantId,
            Name = name,
            Position = await NextPosition(db.Categories.Select(c => c.Position)),
        };

        db.Categories.Add(category);
        await Save(editor, $"Added the Category {name.Display}");

        return new MenuEditResult.Done<Category>(category);
    }

    public async Task<MenuEditResult> AddItem(Editor editor, MenuItemDraft draft)
    {
        draft = Cleaned(draft);
        if (WhyInvalid(draft) is { } reason)
        {
            return new MenuEditResult.Invalid(reason);
        }

        if (await db.Categories.SingleOrDefaultAsync(c => c.Id == draft.CategoryId) is not { } category)
        {
            return new MenuEditResult.NotFound();
        }

        var item = new MenuItem
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = db.RestaurantId,
            Name = draft.Name,
            Position = await NextItemPosition(draft.CategoryId),
        };

        Apply(draft, item);
        db.MenuItems.Add(item);
        await Save(editor, $"Added {item.Name.Display} to {category.Name.Display}");

        return new MenuEditResult.Done<MenuItem>(item);
    }

    public async Task<MenuEditResult> RenameCategory(Editor editor, Guid id, Bilingual name)
    {
        name = Bilingual.Entered(name.En, name.Bn);
        if (WhyInvalidCategoryName(name) is { } reason)
        {
            return new MenuEditResult.Invalid(reason);
        }

        if (await db.Categories.SingleOrDefaultAsync(c => c.Id == id) is not { } category)
        {
            return new MenuEditResult.NotFound();
        }

        var was = category.Name;
        category.Name = name;
        await Save(editor, $"Renamed the Category {was.Display} to {name.Display}");

        return new MenuEditResult.Done<Category>(category);
    }

    /// <summary>Changes a Menu Item; moved to another Category, it goes to the end of that one.</summary>
    public async Task<MenuEditResult> UpdateItem(Editor editor, Guid id, MenuItemDraft draft)
    {
        draft = Cleaned(draft);
        if (WhyInvalid(draft) is { } reason)
        {
            return new MenuEditResult.Invalid(reason);
        }

        if (await db.MenuItems.SingleOrDefaultAsync(m => m.Id == id) is not { } item
            || !await db.Categories.AnyAsync(c => c.Id == draft.CategoryId))
        {
            return new MenuEditResult.NotFound();
        }

        if (item.CategoryId != draft.CategoryId)
        {
            item.Position = await NextItemPosition(draft.CategoryId);
        }

        Apply(draft, item);
        await Save(editor, $"Changed {item.Name.Display}");

        return new MenuEditResult.Done<MenuItem>(item);
    }

    /// <summary>The language Guests first see the Menu in.</summary>
    public async Task<MenuEditResult> SetDefaultLanguage(Editor editor, Language language)
    {
        var restaurant = await ScopedRestaurant();
        restaurant.DefaultLanguage = language;
        await Save(editor, $"Set the default language to {(language == Language.Bn ? "Bangla" : "English")}");

        return new MenuEditResult.Saved();
    }

    /// <summary>Puts the Categories in this order (as dragged); it lists every Category once.</summary>
    public async Task<MenuEditResult> OrderCategories(Editor editor, IReadOnlyList<Guid> ids)
    {
        var categories = await db.Categories.ToListAsync();
        if (!ListsEachOnce(ids, categories.Select(c => c.Id)))
        {
            return new MenuEditResult.Invalid("The new order has to list every Category once. Reload and try again.");
        }

        foreach (var category in categories)
        {
            category.Position = IndexOf(ids, category.Id);
        }

        await Save(editor, "Reordered the Categories");

        return new MenuEditResult.Saved();
    }

    /// <summary>Puts a Category's Menu Items in this order (as dragged); it lists every one of them once.</summary>
    public async Task<MenuEditResult> OrderItems(Editor editor, Guid categoryId, IReadOnlyList<Guid> ids)
    {
        if (await db.Categories.SingleOrDefaultAsync(c => c.Id == categoryId) is not { } category)
        {
            return new MenuEditResult.NotFound();
        }

        var items = await db.MenuItems.Where(m => m.CategoryId == categoryId).ToListAsync();
        if (!ListsEachOnce(ids, items.Select(m => m.Id)))
        {
            return new MenuEditResult.Invalid(
                "The new order has to list every Menu Item of the Category once. Reload and try again.");
        }

        foreach (var item in items)
        {
            item.Position = IndexOf(ids, item.Id);
        }

        await Save(editor, $"Reordered {category.Name.Display}");

        return new MenuEditResult.Saved();
    }

    /// <summary>Every Menu edit, newest first, with who made it.</summary>
    public async Task<IReadOnlyList<MenuEdit>> Edits() =>
        await db.MenuEdits.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).ToListAsync();

    /// <summary>Saves a change together with the record of who made it.</summary>
    private async Task Save(Editor editor, string what)
    {
        db.MenuEdits.Add(new MenuEdit
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = db.RestaurantId,
            At = clock.GetUtcNow(),
            EditorKind = editor.Kind,
            EditorId = editor.Id,
            EditorName = editor.Name,
            What = what,
        });

        await db.SaveChangesAsync();
    }

    /// <summary>The Restaurant whose Menu this is.</summary>
    private Task<Restaurant> ScopedRestaurant()
    {
        var restaurantId = db.RestaurantId;

        return db.Restaurants.SingleAsync(r => r.Id == restaurantId);
    }

    private Task<int> NextItemPosition(Guid categoryId) =>
        NextPosition(db.MenuItems.Where(m => m.CategoryId == categoryId).Select(m => m.Position));

    /// <summary>After the last one; positions may have gaps where something moved away.</summary>
    private static async Task<int> NextPosition(IQueryable<int> positions) =>
        (await positions.MaxAsync(p => (int?)p) ?? -1) + 1;

    private static bool ListsEachOnce(IReadOnlyList<Guid> order, IEnumerable<Guid> all) =>
        order.Distinct().Count() == order.Count && order.ToHashSet().SetEquals(all);

    private static int IndexOf(IReadOnlyList<Guid> order, Guid id) => order.ToList().IndexOf(id);

    /// <summary>Texts trimmed, blanks counted as missing; serves-N said as one number means exactly that many.</summary>
    private static MenuItemDraft Cleaned(MenuItemDraft draft) => draft with
    {
        Name = Bilingual.Entered(draft.Name.En, draft.Name.Bn),
        ShortDescription = Bilingual.Entered(draft.ShortDescription.En, draft.ShortDescription.Bn),
        LongDescription = Bilingual.Entered(draft.LongDescription.En, draft.LongDescription.Bn),
        Ingredients = Bilingual.Entered(draft.Ingredients.En, draft.Ingredients.Bn),
        ServesMax = draft.ServesMax ?? draft.ServesMin,
    };

    private static string? WhyInvalidCategoryName(Bilingual name)
    {
        if (name.IsEmpty)
        {
            return "A Category needs a name in Bangla or English.";
        }

        return name.Fits(MaxNameLength) ? null : $"A Category name has at most {MaxNameLength} characters.";
    }

    private static string? WhyInvalid(MenuItemDraft draft)
    {
        if (draft.Name.IsEmpty)
        {
            return "A Menu Item needs a name in Bangla or English.";
        }

        if (!draft.Name.Fits(MaxNameLength))
        {
            return $"A Menu Item's name has at most {MaxNameLength} characters.";
        }

        if (!draft.ShortDescription.Fits(MaxShortDescriptionLength))
        {
            return $"A short description has at most {MaxShortDescriptionLength} characters.";
        }

        if (!draft.LongDescription.Fits(MaxLongDescriptionLength))
        {
            return $"A long description has at most {MaxLongDescriptionLength} characters.";
        }

        if (!draft.Ingredients.Fits(MaxIngredientsLength))
        {
            return $"Ingredients have at most {MaxIngredientsLength} characters.";
        }

        if (draft.PriceTaka is < 0 or > MaxPriceTaka)
        {
            return $"A price is a whole number of taka, from 0 to {MaxPriceTaka:N0}.";
        }

        if (draft is { ServesMin: null, ServesMax: null })
        {
            return null;
        }

        var servesMakesSense = draft.ServesMin is >= 1 and <= MaxServes
            && draft.ServesMax is >= 1 and <= MaxServes
            && draft.ServesMin <= draft.ServesMax;

        return servesMakesSense
            ? null
            : $"Serves is one number, or a range from a smaller to a larger one, between 1 and {MaxServes}.";
    }

    private static void Apply(MenuItemDraft draft, MenuItem item)
    {
        item.CategoryId = draft.CategoryId;
        item.Name = draft.Name;
        item.ShortDescription = draft.ShortDescription;
        item.LongDescription = draft.LongDescription;
        item.Ingredients = draft.Ingredients;
        item.PricePoisha = draft.PriceTaka * 100;
        item.ServesMin = draft.ServesMin;
        item.ServesMax = draft.ServesMax;
        item.Hidden = draft.Hidden;
    }
}
