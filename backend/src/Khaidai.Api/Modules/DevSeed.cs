using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Api.Modules;

/// <summary>
/// Development only: one demo Restaurant so the apps have something to show before the
/// Admin and Menu editor exist. Guest URL: /t/demo-7. Kitchen: /kitchen, signed in as the
/// demo Kitchen Staff member below.
/// </summary>
public static class DevSeed
{
    public const string RestaurantSlug = "star-kabab";
    public const string TableKey = "demo-7";
    public const string KitchenPhone = "01700000007";
    public const string KitchenPin = "1234";

    public static async Task Run(KhaidaiDb db, TimeProvider clock)
    {
        var restaurant = await db.Restaurants.SingleOrDefaultAsync(r => r.Slug == RestaurantSlug)
            ?? await AddRestaurant(db);

        await db.ScopeTo(restaurant.Id);

        if (!await db.StaffMembers.AnyAsync(s => s.Phone == KitchenPhone))
        {
            var now = clock.GetUtcNow();
            var kitchen = StaffMember.Add(restaurant.Id, "Demo Kitchen", KitchenPhone, StaffRoles.Kitchen, now);
            kitchen.ChoosePin(KitchenPin, now);

            db.Add(kitchen);
            await db.SaveChangesAsync();
        }
    }

    private static async Task<Restaurant> AddRestaurant(KhaidaiDb db)
    {
        var restaurant = new Restaurant
        {
            Id = Guid.CreateVersion7(),
            NameEn = "Star Kabab",
            NameBn = "স্টার কাবাব",
            Slug = RestaurantSlug,
        };

        var table = new Table
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurant.Id,
            Label = "7",
            Key = TableKey,
        };

        var kacchi = new MenuItem
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurant.Id,
            NameEn = "Kacchi Biryani",
            NameBn = "কাচ্চি বিরিয়ানি",
            PricePoisha = 42_000,
            Position = 0,
        };

        db.AddRange(restaurant, table, kacchi);
        await db.ScopeTo(restaurant.Id);
        await db.SaveChangesAsync();

        return restaurant;
    }
}
