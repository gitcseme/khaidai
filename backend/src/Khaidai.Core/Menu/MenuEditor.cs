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
    long PricePoisha,
    int? ServesMin,
    int? ServesMax,
    bool Hidden,
    IReadOnlyList<OptionGroupDraft> OptionGroups,
    MenuItemTags Tags = MenuItemTags.None,
    int? SpiceLevel = null,
    bool Recommended = false);

/// <summary>A Category as the Menu editor sends it, to add or to change.</summary>
/// <param name="Colour">From <see cref="CategoryColours"/>; null keeps it, or gives a new Category the next in turn.</param>
public sealed record CategoryDraft(Bilingual Name, ServingHours? ServingHours = null, string? Colour = null);

/// <summary>An Option Group as the Menu editor sends it; <paramref name="Id"/> names one to keep, null a new one.</summary>
public sealed record OptionGroupDraft(
    Guid? Id,
    Bilingual Name,
    bool PickSeveral,
    bool Required,
    int? MaxPicks,
    IReadOnlyList<OptionDraft> Options);

/// <summary>An Option as the Menu editor sends it; <paramref name="Id"/> names one to keep, null a new one.</summary>
public sealed record OptionDraft(Guid? Id, Bilingual Name, long PriceAdditionPoisha, int? ServesMin, int? ServesMax);

/// <param name="ReadAt">When it was read: a Menu Item is Sold Out or not as of then.</param>
/// <param name="MaxPhotosPerMenuItem">How many photos Khaidai Admin lets the Restaurant give each Menu Item.</param>
/// <param name="VideoAllowed">Whether Khaidai Admin lets the Restaurant give each Menu Item a video.</param>
public sealed record EditorMenu(
    Language DefaultLanguage,
    IReadOnlyList<MenuSection> Categories,
    DateTimeOffset ReadAt,
    int MaxPhotosPerMenuItem,
    bool VideoAllowed);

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
    public const long MaxPricePoisha = 100_000_000; // a million taka
    public const int MaxServes = 50;
    public const int MaxOptionGroups = 10;
    public const int MaxOptionsPerGroup = 20;
    public const int MaxRecommended = 5;

    private const long PoishaPerTaka = 100;

    /// <summary>The whole Menu, Hidden Menu Items included, Categories and Menu Items in order.</summary>
    public async Task<EditorMenu> Load()
    {
        var restaurant = await ScopedRestaurant();

        return new EditorMenu(
            restaurant.DefaultLanguage,
            await MenuSections.Load(db, db.MenuItems),
            clock.GetUtcNow(),
            restaurant.MaxPhotosPerMenuItem,
            restaurant.VideoAllowed);
    }

    public async Task<Outcome<Category>> AddCategory(Editor editor, CategoryDraft draft)
    {
        draft = Cleaned(draft);
        if (WhyInvalid(draft) is { } reason)
        {
            return Refusal.Invalid(reason);
        }

        var category = new Category
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = db.RestaurantId,
            Name = draft.Name,
            ServingHours = draft.ServingHours,
            Colour = draft.Colour ?? CategoryColours.InTurn(await db.Categories.CountAsync()),
            Position = await NextPosition(db.Categories.Select(c => c.Position)),
        };

        db.Categories.Add(category);
        await Save(editor, $"Added the Category {draft.Name.Display}{ServedWhen(draft.ServingHours)}");

        return category;
    }

    public async Task<Outcome<MenuItem>> AddItem(Editor editor, MenuItemDraft draft)
    {
        draft = Cleaned(draft);
        if (WhyInvalid(draft) is { } reason)
        {
            return Refusal.Invalid(reason);
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        if (await db.Categories.SingleOrDefaultAsync(c => c.Id == draft.CategoryId) is not { } category)
        {
            return Refusal.NotFound();
        }

        if (draft.Recommended && await TooManyRecommended(besides: null) is { } tooMany)
        {
            return tooMany;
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
        await transaction.CommitAsync();

        return item;
    }

    /// <summary>Renames a Category and sets its Serving Hours.</summary>
    public async Task<Outcome<Category>> UpdateCategory(Editor editor, Guid id, CategoryDraft draft)
    {
        draft = Cleaned(draft);
        if (WhyInvalid(draft) is { } reason)
        {
            return Refusal.Invalid(reason);
        }

        if (await db.Categories.SingleOrDefaultAsync(c => c.Id == id) is not { } category)
        {
            return Refusal.NotFound();
        }

        var was = category.Name;
        var what = was == draft.Name
            ? $"Changed the Category {draft.Name.Display}"
            : $"Renamed the Category {was.Display} to {draft.Name.Display}";

        category.Name = draft.Name;
        category.ServingHours = draft.ServingHours;
        category.Colour = draft.Colour ?? category.Colour;
        await Save(editor, what + ServedWhen(draft.ServingHours));

        return category;
    }

    /// <summary>Changes a Menu Item; moved to another Category, it goes to the end of that one.</summary>
    public async Task<Outcome<MenuItem>> UpdateItem(Editor editor, Guid id, MenuItemDraft draft)
    {
        draft = Cleaned(draft);
        if (WhyInvalid(draft) is { } reason)
        {
            return Refusal.Invalid(reason);
        }

        await using var transaction = await db.Database.BeginTransactionAsync();

        if (await db.MenuItems.WithOptionGroups().WithMedia().SingleOrDefaultAsync(m => m.Id == id) is not { } item
            || !await db.Categories.AnyAsync(c => c.Id == draft.CategoryId))
        {
            return Refusal.NotFound();
        }

        if (draft.Recommended && await TooManyRecommended(besides: id) is { } tooMany)
        {
            return tooMany;
        }

        if (item.CategoryId != draft.CategoryId)
        {
            item.Position = await NextItemPosition(draft.CategoryId);
        }

        Apply(draft, item);
        await Save(editor, $"Changed {item.Name.Display}");
        await transaction.CommitAsync();

        return item;
    }

    /// <summary>
    /// A refusal when the Restaurant has its most Recommended Menu Items already, <paramref name="besides"/> the one
    /// being changed. Locks the Restaurant until the transaction ends, so two Managers can't both pick the sixth.
    /// </summary>
    private async Task<Refusal?> TooManyRecommended(Guid? besides)
    {
        await db.Restaurants.LockSingleOrDefault(r => r.Id, db.RestaurantId);

        return await db.MenuItems.CountAsync(m => m.Recommended && m.Id != besides) >= MaxRecommended
            ? Refusal.Conflict($"A Restaurant has at most {MaxRecommended} Recommended Menu Items. Take one off first.")
            : null;
    }

    /// <summary>", served 07:00–11:00" for the Menu edit history; nothing when it is served all day.</summary>
    private static string ServedWhen(ServingHours? hours) =>
        hours is null ? "" : $", served {ServingHours.Clock(hours.From)}–{ServingHours.Clock(hours.Until)}";

    /// <summary>The language Guests first see the Menu in.</summary>
    public async Task<Outcome<Saved>> SetDefaultLanguage(Editor editor, Language language)
    {
        var restaurant = await ScopedRestaurant();
        restaurant.DefaultLanguage = language;
        await Save(editor, $"Set the default language to {language.Name()}");

        return Saved.Now;
    }

    /// <summary>Puts the Categories in this order (as dragged); it lists every Category once.</summary>
    public async Task<Outcome<Saved>> OrderCategories(Editor editor, IReadOnlyList<Guid> ids)
    {
        var categories = await db.Categories.ToListAsync();
        if (!ListsEachOnce(ids, categories.Select(c => c.Id)))
        {
            return Refusal.Invalid("The new order has to list every Category once. Reload and try again.");
        }

        foreach (var category in categories)
        {
            category.Position = IndexOf(ids, category.Id);
        }

        await Save(editor, "Reordered the Categories");

        return Saved.Now;
    }

    /// <summary>Puts a Category's Menu Items in this order (as dragged); it lists every one of them once.</summary>
    public async Task<Outcome<Saved>> OrderItems(Editor editor, Guid categoryId, IReadOnlyList<Guid> ids)
    {
        if (await db.Categories.SingleOrDefaultAsync(c => c.Id == categoryId) is not { } category)
        {
            return Refusal.NotFound();
        }

        var items = await db.MenuItems.Where(m => m.CategoryId == categoryId).ToListAsync();
        if (!ListsEachOnce(ids, items.Select(m => m.Id)))
        {
            return Refusal.Invalid(
                "The new order has to list every Menu Item of the Category once. Reload and try again.");
        }

        foreach (var item in items)
        {
            item.Position = IndexOf(ids, item.Id);
        }

        await Save(editor, $"Reordered {category.Name.Display}");

        return Saved.Now;
    }

    /// <summary>Every Menu edit, newest first, with who made it.</summary>
    public async Task<IReadOnlyList<MenuEdit>> Edits() =>
        await db.MenuEdits.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).ToListAsync();

    /// <summary>Saves a change together with the record of who made it.</summary>
    private async Task Save(Editor editor, string what)
    {
        db.MenuEdits.Add(MenuEdit.By(editor, db.RestaurantId, clock.GetUtcNow(), what));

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
        OptionGroups = draft.OptionGroups
            .Select(g => g with
            {
                Name = Bilingual.Entered(g.Name.En, g.Name.Bn),
                Options = g.Options
                    .Select(o => o with
                    {
                        Name = Bilingual.Entered(o.Name.En, o.Name.Bn),
                        ServesMax = o.ServesMax ?? o.ServesMin,
                    })
                    .ToList(),
            })
            .ToList(),
    };

    private static CategoryDraft Cleaned(CategoryDraft draft) =>
        draft with { Name = Bilingual.Entered(draft.Name.En, draft.Name.Bn) };

    private static string? WhyInvalid(CategoryDraft draft)
    {
        if (draft.Name.IsEmpty)
        {
            return "A Category needs a name in Bangla or English.";
        }

        if (!draft.Name.Fits(MaxNameLength))
        {
            return $"A Category name has at most {MaxNameLength} characters.";
        }

        if (draft.Colour is { } colour && !CategoryColours.IsOne(colour))
        {
            return "Pick the Category's colour from Khaidai's colours.";
        }

        return draft.ServingHours is { } hours && hours.From == hours.Until
            ? "Serving Hours start and end at different times; leave them out for all day."
            : null;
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

        if (!IsWholeTaka(draft.PricePoisha))
        {
            return $"A price is a whole number of taka, from 0 to {MaxPricePoisha / PoishaPerTaka:N0}.";
        }

        if (!ServesMakesSense(draft.ServesMin, draft.ServesMax))
        {
            return WrongServes;
        }

        if (draft.OptionGroups.Count > MaxOptionGroups)
        {
            return $"A Menu Item has at most {MaxOptionGroups} Option Groups.";
        }

        if (draft.SpiceLevel is < 0 or > MenuItemTagList.MaxSpiceLevel)
        {
            return $"A spice level is from 0, not spicy, to {MenuItemTagList.MaxSpiceLevel}.";
        }

        return draft.OptionGroups.Select(WhyInvalid).FirstOrDefault(reason => reason is not null);
    }

    private static string? WhyInvalid(OptionGroupDraft group)
    {
        if (group.Name.IsEmpty)
        {
            return "An Option Group needs a name in Bangla or English.";
        }

        if (!group.Name.Fits(MaxNameLength))
        {
            return $"An Option Group's name has at most {MaxNameLength} characters.";
        }

        if (group.Options.Count is 0 or > MaxOptionsPerGroup)
        {
            return $"{group.Name.Display} needs from 1 to {MaxOptionsPerGroup} Options.";
        }

        if (group.MaxPicks is not null && !group.PickSeveral)
        {
            return $"{group.Name.Display} is pick-one, so it has no maximum.";
        }

        if (group.MaxPicks is { } max && (max < 1 || max > group.Options.Count))
        {
            return $"At most {max} makes no sense for {group.Name.Display}, which has {group.Options.Count} Options.";
        }

        foreach (var option in group.Options)
        {
            if (option.Name.IsEmpty)
            {
                return $"Every Option of {group.Name.Display} needs a name in Bangla or English.";
            }

            if (!option.Name.Fits(MaxNameLength))
            {
                return $"An Option's name has at most {MaxNameLength} characters.";
            }

            if (!IsWholeTaka(option.PriceAdditionPoisha))
            {
                return $"What {option.Name.Display} adds to the price is a whole number of taka, from 0 to "
                    + $"{MaxPricePoisha / PoishaPerTaka:N0}.";
            }

            if (!ServesMakesSense(option.ServesMin, option.ServesMax))
            {
                return WrongServes;
            }
        }

        return null;
    }

    /// <summary>Money is kept in poisha, but the Menu is priced in whole taka.</summary>
    private static bool IsWholeTaka(long poisha) => poisha is >= 0 and <= MaxPricePoisha && poisha % PoishaPerTaka == 0;

    private static readonly string WrongServes =
        $"Serves is one number, or a range from a smaller to a larger one, between 1 and {MaxServes}.";

    /// <summary>Unsaid, one number, or a range from smaller to larger, within reason.</summary>
    private static bool ServesMakesSense(int? min, int? max) =>
        (min, max) is (null, null)
        || (min is >= 1 and <= MaxServes && max is >= 1 and <= MaxServes && min <= max);

    private void Apply(MenuItemDraft draft, MenuItem item)
    {
        item.CategoryId = draft.CategoryId;
        item.Name = draft.Name;
        item.ShortDescription = draft.ShortDescription;
        item.LongDescription = draft.LongDescription;
        item.Ingredients = draft.Ingredients;
        item.PricePoisha = draft.PricePoisha;
        item.ServesMin = draft.ServesMin;
        item.ServesMax = draft.ServesMax;
        item.Hidden = draft.Hidden;
        item.Tags = draft.Tags;
        item.SpiceLevel = draft.SpiceLevel;
        item.Recommended = draft.Recommended;
        item.OptionGroups = Reconciled(item.OptionGroups, draft.OptionGroups, g => g.Id, (draft, position, kept) =>
        {
            var group = kept ?? new OptionGroup
            {
                Id = Guid.CreateVersion7(),
                RestaurantId = item.RestaurantId,
                MenuItemId = item.Id,
                Name = draft.Name,
            };

            group.Name = draft.Name;
            group.PickSeveral = draft.PickSeveral;
            group.Required = draft.Required;
            group.MaxPicks = draft.MaxPicks;
            group.Position = position;
            group.Options = Reconciled(group.Options, draft.Options, o => o.Id, (optionDraft, optionPosition, keptOption) =>
            {
                var option = keptOption ?? new Option
                {
                    Id = Guid.CreateVersion7(),
                    RestaurantId = item.RestaurantId,
                    OptionGroupId = group.Id,
                    Name = optionDraft.Name,
                };

                option.Name = optionDraft.Name;
                option.PriceAdditionPoisha = optionDraft.PriceAdditionPoisha;
                option.ServesMin = optionDraft.ServesMin;
                option.ServesMax = optionDraft.ServesMax;
                option.Position = optionPosition;

                return option;
            });

            return group;
        });
    }

    /// <summary>
    /// What the editor sent, in its order, with the database told what changed: an entry that names one of
    /// <paramref name="current"/> changes it and keeps its id, so a Guest's Menu loaded earlier still points at it;
    /// the rest are added. What it leaves out is removed.
    /// </summary>
    private List<TEntity> Reconciled<TEntity, TDraft>(
        List<TEntity> current,
        IReadOnlyList<TDraft> drafts,
        Func<TDraft, Guid?> idOf,
        Func<TDraft, int, TEntity?, TEntity> make)
        where TEntity : Entity
    {
        var byId = current.ToDictionary(e => e.Id);
        var kept = drafts
            .Select((draft, position) =>
            {
                if (idOf(draft) is { } id && byId.Remove(id, out var existing))
                {
                    return make(draft, position, existing);
                }

                // Added explicitly: found through a navigation, a row whose id is set already would count as changed.
                var added = make(draft, position, null);
                db.Add(added);

                return added;
            })
            .ToList();

        db.RemoveRange(byId.Values);

        return kept;
    }
}
