using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Guests find a Restaurant before their visit: by its name in Bangla or English, in one Area or all of them. Only
/// Restaurants that are live, online and listed are found. Every test works in an Area of its own, since the
/// Restaurants of other tests are in the finder too.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class FinderTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Guest_finds_a_Restaurant_by_its_English_name_with_its_logo_names_and_Area()
    {
        var area = await NewArea();
        var star = await RestaurantIn(area, "Star Kabab", "স্টার কাবাব");
        var logo = await (await app.SignedInStaff(star, StaffRole.Owner)).UploadedLogo(Photos.Dish(400, 400));

        var results = await app.NewGuestPhone().Find("kabab", area.Id);

        var result = Assert.Single(results);
        Assert.Equal(star.Slug, result.Slug);
        Assert.Equal(new Bilingual("Star Kabab", "স্টার কাবাব"), result.Name);
        Assert.Equal(area, result.Area);
        Assert.Equal(logo.LogoUrl, result.LogoUrl);
    }

    [Theory]
    [InlineData("কাবাব")] // part of its Bangla name
    [InlineData("STAR")] // in any case
    [InlineData("Kabob")] // a typo, which trigrams still match
    [InlineData("কাবোব")] // a typo in Bangla too
    [InlineData("tar Ka")] // any part of a name
    public async Task A_Guest_finds_a_Restaurant_by_its_name_in_Bangla_or_English(string search)
    {
        var area = await NewArea();
        var star = await RestaurantIn(area, "Star Kabab", "স্টার কাবাব");
        await RestaurantIn(area, "Kacchi Bhai", "কাচ্চি ভাই");

        var results = await app.NewGuestPhone().Find(search, area.Id);

        Assert.Equal([star.Slug], results.Select(r => r.Slug));
    }

    [Fact]
    public async Task The_closest_name_comes_first()
    {
        var area = await NewArea();
        var kabab = await RestaurantIn(area, "Kabab Ghor", "কাবাব ঘর");
        var star = await RestaurantIn(area, "Star Kabob", "স্টার কাবোব");

        var results = await app.NewGuestPhone().Find("kabob", area.Id);

        Assert.Equal([star.Slug, kabab.Slug], results.Select(r => r.Slug));
    }

    [Fact]
    public async Task A_search_for_percent_signs_matches_only_them()
    {
        var area = await NewArea();
        await RestaurantIn(area, "Star Kabab", "স্টার কাবাব");

        Assert.Empty(await app.NewGuestPhone().Find("%", area.Id));
    }

    [Fact]
    public async Task An_Area_shows_its_Restaurants_by_name_and_All_areas_shows_every_Area()
    {
        var dhanmondi = await NewArea();
        var gulshan = await NewArea();
        // Other tests' Restaurants are in "All areas" too: this test's own have a word of their own.
        var word = $"x{Guid.NewGuid():N}"[..12];
        var star = await RestaurantIn(dhanmondi, $"Star Kabab {word}", "স্টার কাবাব");
        var panshi = await RestaurantIn(dhanmondi, $"Panshi {word}", "পানসী");
        var kacchi = await RestaurantIn(gulshan, $"Kacchi Bhai {word}", "কাচ্চি ভাই");
        var guest = app.NewGuestPhone();

        Assert.Equal([panshi.Slug, star.Slug], (await guest.Find(areaId: dhanmondi.Id)).Select(r => r.Slug));
        Assert.Equal([kacchi.Slug], (await guest.Find(areaId: gulshan.Id)).Select(r => r.Slug));
        Assert.Equal([kacchi.Slug, panshi.Slug, star.Slug], (await guest.Find(word)).Select(r => r.Slug));
    }

    [Fact]
    public async Task A_Restaurant_is_found_only_once_it_has_gone_live()
    {
        var area = await NewArea();
        var moon = await app.RestaurantFromBackOffice();
        var owner = await app.SignedInStaff(moon, StaffRole.Owner);
        await owner.ChangedProfile(new ProfileRequest("Moon Biryani", "মুন বিরিয়ানি", area.Id, null, null, null));
        var guest = app.NewGuestPhone();

        Assert.Empty(await guest.Find(areaId: area.Id));

        (await owner.GoLive()).EnsureSuccessStatusCode();

        Assert.Equal([moon.Slug], (await guest.Find(areaId: area.Id)).Select(r => r.Slug));
    }

    [Fact]
    public async Task A_Restaurant_Khaidai_Admin_has_taken_offline_is_not_found()
    {
        var area = await NewArea();
        var star = await RestaurantIn(area, "Star Kabab", "স্টার কাবাব");
        var admin = await app.SignedInAdmin();
        var guest = app.NewGuestPhone();

        (await admin.TakeOffline(star.Slug)).EnsureSuccessStatusCode();
        Assert.Empty(await guest.Find(areaId: area.Id));

        (await admin.TakeOffline(star.Slug, offline: false)).EnsureSuccessStatusCode();
        Assert.Equal([star.Slug], (await guest.Find(areaId: area.Id)).Select(r => r.Slug));
    }

    [Theory]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task A_Manager_or_Owner_takes_the_Restaurant_out_of_the_finder_and_back(StaffRole role)
    {
        var area = await NewArea();
        var star = await RestaurantIn(area, "Star Kabab", "স্টার কাবাব");
        var staff = await app.SignedInStaff(star, role);
        var guest = app.NewGuestPhone();
        Assert.True((await staff.Profile()).ListedInFinder);

        var response = await staff.ListInFinder(false);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new FinderListingDto(false), await response.Content.ReadFromJsonAsync<FinderListingDto>());
        Assert.False((await staff.Profile()).ListedInFinder);
        Assert.Empty(await guest.Find(areaId: area.Id));
        Assert.Empty(await guest.Find("Star Kabab", area.Id));

        // Its public link still opens: only the finder leaves it out.
        Assert.Equal(star.Slug, (await guest.PublicPage(star.Slug)).Slug);

        (await staff.ListInFinder(true)).EnsureSuccessStatusCode();
        Assert.Equal([star.Slug], (await guest.Find(areaId: area.Id)).Select(r => r.Slug));
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Other_Roles_may_not_take_the_Restaurant_out_of_the_finder(StaffRole role)
    {
        var area = await NewArea();
        var star = await RestaurantIn(area, "Star Kabab", "স্টার কাবাব");
        var staff = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.ListInFinder(false)).StatusCode);
        Assert.Single(await app.NewGuestPhone().Find(areaId: area.Id));
    }

    [Fact]
    public async Task Only_signed_in_Staff_may_change_the_listing()
    {
        var response = await app.NewGuestPhone().Http.PutAsJsonAsync(
            FinderScreens.ListingPath,
            new FinderListingRequest(false));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<AreaDto> NewArea() =>
        await (await app.SignedInAdmin()).AddedArea($"City {Guid.NewGuid():N}"[..14], "শহর", "Dhanmondi", "ধানমন্ডি");

    /// <summary>A live Restaurant with these names, in this Area.</summary>
    private async Task<SeededRestaurant> RestaurantIn(AreaDto? area, string nameEn, string nameBn)
    {
        var restaurant = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(restaurant, StaffRole.Owner);
        await owner.ChangedProfile(new ProfileRequest(nameEn, nameBn, area?.Id, null, null, null));

        return restaurant;
    }
}
