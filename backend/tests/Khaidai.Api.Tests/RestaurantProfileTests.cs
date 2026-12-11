using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;
using SkiaSharp;

namespace Khaidai.Api.Tests;

/// <summary>
/// Owners and Managers set what Guests read about their Restaurant: its names, its Area from Khaidai Admin's list,
/// address, phone, opening hours, logo and cover photo. Only Khaidai Admin changes its slug.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class RestaurantProfileTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_Manager_sets_the_profile()
    {
        var star = await app.Arrange.Restaurant();
        var dhanmondi = await AnArea();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var changed = await manager.ChangedProfile(new ProfileRequest(
            "Star Kabab & Restaurant",
            "স্টার কাবাব অ্যান্ড রেস্টুরেন্ট",
            dhanmondi.Id,
            " House 12, Road 5, Dhanmondi ",
            "+880 1711-000000",
            "Every day 11:00–23:00"));

        Assert.Equal(changed, await manager.Profile());
        Assert.Equal(new Bilingual("Star Kabab & Restaurant", "স্টার কাবাব অ্যান্ড রেস্টুরেন্ট"), changed.Name);
        Assert.Equal(star.Slug, changed.Slug);
        Assert.Equal($"https://khaidai.test/r/{star.Slug}", changed.PublicUrl);
        Assert.Equal(dhanmondi.Id, changed.AreaId);
        Assert.Equal("House 12, Road 5, Dhanmondi", changed.Address);
        Assert.Equal("+880 1711-000000", changed.Phone);
        Assert.Equal("Every day 11:00–23:00", changed.OpeningHours);
        Assert.True(changed.Live);
        Assert.False(changed.Offline);
    }

    [Fact]
    public async Task Address_phone_and_opening_hours_may_be_left_blank()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var changed = await owner.ChangedProfile(new ProfileRequest("Star Kabab", "স্টার কাবাব", null, " ", null, ""));

        Assert.Null(changed.AreaId);
        Assert.Null(changed.Address);
        Assert.Null(changed.Phone);
        Assert.Null(changed.OpeningHours);
    }

    [Theory]
    [InlineData("call us", "A phone number is digits, with spaces, hyphens or a leading +, such as 01711-000000.")]
    [InlineData("12", "A phone number is digits, with spaces, hyphens or a leading +, such as 01711-000000.")]
    public async Task A_phone_number_Guests_can_call(string phone, string why)
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var response = await owner.ChangeProfile(new ProfileRequest("Star Kabab", "স্টার কাবাব", null, null, phone, null));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal(why, await response.ProblemDetail());
    }

    [Fact]
    public async Task The_Area_comes_from_Khaidai_Admins_list()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var response = await owner.ChangeProfile(
            new ProfileRequest("Star Kabab", "স্টার কাবাব", Guid.NewGuid(), null, null, null));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("Pick the Area from the list.", await response.ProblemDetail());
    }

    [Fact]
    public async Task A_Restaurant_keeps_its_name_in_both_languages()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var response = await owner.ChangeProfile(new ProfileRequest("Star Kabab", "", null, null, null, null));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("A Restaurant needs its name in both Bangla and English.", await response.ProblemDetail());
    }

    [Fact]
    public async Task An_address_or_opening_hours_too_long_is_refused()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var address = await owner.ChangeProfile(
            new ProfileRequest("Star Kabab", "স্টার কাবাব", null, new string('a', 201), null, null));
        var hours = await owner.ChangeProfile(
            new ProfileRequest("Star Kabab", "স্টার কাবাব", null, null, null, new string('a', 301)));

        Assert.Equal("An address is at most 200 characters.", await address.ProblemDetail());
        Assert.Equal("Opening hours are at most 300 characters.", await hours.ProblemDetail());
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    public async Task Only_Owners_and_Managers_set_the_profile(StaffRole role)
    {
        var star = await app.Arrange.Restaurant();
        var staff = await app.SignedInStaff(star, role);

        var response = await staff.ChangeProfile(new ProfileRequest("Mine", "আমার", null, null, null, null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.UploadLogo(Photos.Dish(400, 400))).StatusCode);
        Assert.Equal("Star Kabab", (await (await app.SignedInStaff(star, StaffRole.Owner)).Profile()).Name.En);
    }

    [Fact]
    public async Task Staff_cant_change_the_slug()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var response = await owner.Http.PutAsJsonAsync(
            ProfileScreens.ProfilePath,
            new { nameEn = "Star Kabab", nameBn = "স্টার কাবাব", slug = "my-own-slug" });

        response.EnsureSuccessStatusCode();
        Assert.Equal(star.Slug, (await owner.Profile()).Slug);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.Http.PutSlugAsync(star.Slug, "my-own-slug")).StatusCode);
    }

    [Fact]
    public async Task A_logo_is_made_square_for_the_public_page()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var profile = await owner.UploadedLogo(Photos.Dish(600, 500));

        var logo = await app.NewGuestPhone().Http.Download(profile.LogoUrl!);
        Assert.Equal((192, 192, SKEncodedImageFormat.Webp), logo.Read());
        Assert.Equal(profile, await owner.Profile());
    }

    [Fact]
    public async Task A_cover_photo_is_made_wide_for_the_public_page()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var profile = await owner.UploadedCover(Photos.Dish(1440, 1080));

        var cover = await app.NewGuestPhone().Http.Download(profile.CoverUrl!);
        Assert.Equal((640, 336, SKEncodedImageFormat.Webp), cover.Read());
    }

    [Fact]
    public async Task A_new_logo_replaces_the_old_one_and_it_can_be_removed()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var first = await owner.UploadedLogo(Photos.Dish(400, 400));

        var second = await owner.UploadedLogo(Photos.Dish(500, 500));
        Assert.NotEqual(first.LogoUrl, second.LogoUrl);
        Assert.Equal(HttpStatusCode.NotFound, (await app.NewGuestPhone().Http.GetAsync(first.LogoUrl)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await owner.RemoveLogo()).StatusCode);
        Assert.Null((await owner.Profile()).LogoUrl);
        Assert.Equal(HttpStatusCode.NotFound, (await app.NewGuestPhone().Http.GetAsync(second.LogoUrl)).StatusCode);
    }

    [Fact]
    public async Task A_logo_or_cover_too_small_to_stay_sharp_is_refused()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var logo = await owner.UploadLogo(Photos.Dish(100, 100));
        var cover = await owner.UploadCover(Photos.Dish(800, 600));
        var notAPhoto = await owner.UploadCover(Photos.NotAPhoto);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, logo.StatusCode);
        Assert.Equal("A photo is at least 192 × 192 pixels, so it stays sharp.", await logo.ProblemDetail());
        Assert.Equal("A photo is at least 1200 × 630 pixels, so it stays sharp.", await cover.ProblemDetail());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, notAPhoto.StatusCode);
        Assert.Null((await owner.Profile()).CoverUrl);
    }

    [Fact]
    public async Task Khaidai_Admin_cant_remove_an_Area_a_Restaurant_is_in()
    {
        var star = await app.Arrange.Restaurant();
        var area = await AnArea();
        await (await app.SignedInStaff(star, StaffRole.Owner)).ChangedProfile(
            new ProfileRequest("Star Kabab", "স্টার কাবাব", area.Id, null, null, null));

        var response = await (await app.SignedInAdmin()).RemoveArea(area.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(
            $"{area.City.En} › {area.Name.En} has 1 Restaurant in it. Move them to another Area first.",
            await response.ProblemDetail());
    }

    private async Task<AreaDto> AnArea() =>
        await (await app.SignedInAdmin()).AddedArea($"Dhaka {Guid.NewGuid():N}"[..14], "ঢাকা", "Dhanmondi", "ধানমন্ডি");
}
