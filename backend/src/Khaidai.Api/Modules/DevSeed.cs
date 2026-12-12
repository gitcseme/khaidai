using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Api.Modules;

/// <summary>
/// Development only: one demo Restaurant so the apps have something to show from the start.
/// Guest URL: /t/demo-7. Kitchen: /kitchen, signed in as the demo Kitchen Staff member;
/// Team: /team, signed in as the demo Manager; Orders: /orders, signed in as the demo Owner for any day. All use the
/// PIN below.
/// </summary>
public static class DevSeed
{
    public const string RestaurantSlug = "star-kabab";
    public const string TableKey = "demo-7";
    public const string KitchenPhone = "01700000007";
    public const string ManagerPhone = "01700000001";
    public const string OwnerPhone = "01700000009";
    public const string DemoPin = "1234";

    public static async Task Run(KhaidaiDb db, TimeProvider clock)
    {
        var restaurant = await db.Restaurants.SingleOrDefaultAsync(r => r.Slug == RestaurantSlug)
            ?? await AddRestaurant(db, clock);

        await db.ScopeTo(restaurant.Id);
        await AddStaff(db, clock, restaurant, "Demo Kitchen", KitchenPhone, StaffRoles.Kitchen);
        await AddStaff(db, clock, restaurant, "Demo Manager", ManagerPhone, StaffRoles.Manager);
        await AddStaff(db, clock, restaurant, "Demo Owner", OwnerPhone, StaffRoles.Owner);
    }

    private static async Task AddStaff(
        KhaidaiDb db,
        TimeProvider clock,
        Restaurant restaurant,
        string name,
        string phone,
        StaffRoles roles)
    {
        if (await db.StaffMembers.AnyAsync(s => s.Phone == phone))
        {
            return;
        }

        var now = clock.GetUtcNow();
        var member = StaffMember.Add(restaurant.Id, name, phone, roles, now);
        member.ChoosePin(DemoPin, now);

        db.Add(member);
        await db.SaveChangesAsync();
    }

    private static async Task<Restaurant> AddRestaurant(KhaidaiDb db, TimeProvider clock)
    {
        var restaurant = new Restaurant
        {
            Id = Guid.CreateVersion7(),
            NameEn = "Star Kabab",
            NameBn = "স্টার কাবাব",
            Slug = RestaurantSlug,

            // Gone live, so its Table opens straight away.
            LiveSince = clock.GetUtcNow(),
        };

        var table = new Table
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurant.Id,
            Label = "7",
            Key = TableKey,
        };

        var mains = new Category
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurant.Id,
            Name = new Bilingual("Biryani", "বিরিয়ানি"),
        };

        var kacchi = new MenuItem
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurant.Id,
            CategoryId = mains.Id,
            Name = new Bilingual("Kacchi Biryani", "কাচ্চি বিরিয়ানি"),
            PricePoisha = 42_000,
            Position = 0,
        };

        db.AddRange(restaurant, table, mains, kacchi);
        await db.ScopeTo(restaurant.Id);
        await db.SaveChangesAsync();

        return restaurant;
    }
}
