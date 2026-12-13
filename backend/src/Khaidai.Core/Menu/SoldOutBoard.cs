using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Menu;

/// <summary>A Menu Item as Kitchen marks it: Sold Out for the rest of the business day, or on sale.</summary>
public sealed record SoldOutItem(Guid Id, Bilingual Name, bool SoldOut);

public sealed record SoldOutSection(Category Category, IReadOnlyList<SoldOutItem> Items);

/// <summary>A Menu Item was marked Sold Out or put back on sale, or tapped again as it already was.</summary>
public sealed record SoldOutMarked(Guid RestaurantId) : Happening;

/// <summary>
/// Kitchen (and Managers) mark Menu Items Sold Out until the Restaurant's business-day cut-off, when Sold Out resets
/// by itself, or put them back on sale. Each change is recorded in the Menu's edit history. The unit of work is
/// scoped to the Restaurant already.
/// </summary>
public sealed class SoldOutBoard(KhaidaiDb db, IHappenings happenings, TimeProvider clock)
{
    /// <summary>Every Menu Item Guests see (Hidden ones aren't), by Category in Menu order.</summary>
    public async Task<IReadOnlyList<SoldOutSection>> Sections()
    {
        var now = clock.GetUtcNow();
        var sections = await MenuSections.Load(db, OrderableMenu.ShownIn(db));

        return sections
            .Where(s => s.Items.Count > 0)
            .Select(s => new SoldOutSection(
                s.Category,
                s.Items.Select(i => new SoldOutItem(i.Id, i.Name, i.IsSoldOut(now))).ToList()))
            .ToList();
    }

    public async Task<Outcome<Saved>> Mark(Editor editor, Guid id, bool soldOut)
    {
        if (await db.MenuItems.SingleOrDefaultAsync(m => m.Id == id) is not { } item)
        {
            return Refusal.NotFound();
        }

        var now = clock.GetUtcNow();
        if (item.IsSoldOut(now) != soldOut)
        {
            var restaurantId = db.RestaurantId;
            var restaurant = await db.Restaurants.SingleAsync(r => r.Id == restaurantId);

            item.SoldOutUntil = soldOut ? restaurant.BusinessDayEnd(now) : null;
            db.MenuEdits.Add(MenuEdit.By(
                editor,
                restaurantId,
                now,
                soldOut ? $"Marked {item.Name.Display} Sold Out" : $"Put {item.Name.Display} back on sale"));
            await db.SaveChangesAsync();
        }

        // Every Kitchen screen of the Restaurant reloads its Sold Out list, also after a tap that changed nothing.
        await happenings.Tell(new SoldOutMarked(db.RestaurantId));

        return Saved.Now;
    }
}
