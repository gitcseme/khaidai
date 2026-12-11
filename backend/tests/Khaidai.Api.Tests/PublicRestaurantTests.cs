using System.Net;
using Khaidai.Api.Tests.Harness;
using SkiaSharp;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Restaurant's public link, khaidai.app/r/&lt;slug&gt;, opens its page from anywhere: its profile above the same
/// Menu Guests see at its Tables. Before Go live, or while offline, it says "Opening soon".
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class PublicRestaurantTests(KhaidaiApp app)
{
    [Fact]
    public async Task The_public_page_shows_the_profile_above_the_same_Menu_as_at_the_Table()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var admin = await app.SignedInAdmin();
        var area = await admin.AddedArea($"Dhaka {Guid.NewGuid():N}"[..14], "ঢাকা", "Dhanmondi", "ধানমন্ডি");
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        await owner.ChangedProfile(new ProfileRequest(
            "Star Kabab",
            "স্টার কাবাব",
            area.Id,
            "House 12, Road 5",
            "01711-000000",
            "Every day 11:00–23:00"));
        await owner.UploadedLogo(Photos.Dish(400, 400));
        var profile = await owner.UploadedCover(Photos.Dish(1440, 1080));
        var guest = app.NewGuestPhone();

        var page = await guest.PublicPage(star.Slug);

        Assert.Equal(new Bilingual("Star Kabab", "স্টার কাবাব"), page.Name);
        Assert.Equal(star.Slug, page.Slug);
        Assert.Equal(area, page.Area);
        Assert.Equal("House 12, Road 5", page.Address);
        Assert.Equal("01711-000000", page.Phone);
        Assert.Equal("Every day 11:00–23:00", page.OpeningHours);
        Assert.Equal(profile.LogoUrl, page.LogoUrl);
        Assert.Equal(profile.CoverUrl, page.CoverUrl);
        Assert.Equal((1200, 630, SKEncodedImageFormat.Webp), (await guest.Http.Download(page.PreviewImageUrl!)).Read());
        Assert.Equal("en", page.DefaultLanguage);
        Assert.Equivalent((await guest.Menu(star.TableKey)).Categories, page.Categories, strict: true);
        Assert.Equal(["Kacchi Biryani", "Borhani"], page.Categories.SelectMany(c => c.Items).Select(i => i.Name.En));
    }

    [Fact]
    public async Task A_Restaurant_without_a_profile_yet_still_has_its_page()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));

        var page = await app.NewGuestPhone().PublicPage(star.Slug);

        Assert.Null(page.Area);
        Assert.Null(page.Phone);
        Assert.Null(page.LogoUrl);
        Assert.Null(page.CoverUrl);
        Assert.Null(page.PreviewImageUrl);
        Assert.Single(page.Categories);
    }

    [Fact]
    public async Task No_Restaurant_has_this_slug()
    {
        var response = await app.NewGuestPhone().OpenPublicPage("no-such-restaurant");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_public_link_says_Opening_soon_before_Go_live_and_while_offline()
    {
        var moon = await app.RestaurantFromBackOffice();
        var star = await app.Arrange.Restaurant();
        (await (await app.SignedInAdmin()).TakeOffline(star.Slug)).EnsureSuccessStatusCode();
        var guest = app.NewGuestPhone();

        var notLive = await guest.OpenPublicPage(moon.Slug);
        var offline = await guest.OpenPublicPage(star.Slug);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, notLive.StatusCode);
        Assert.Equal("Opening soon.", await notLive.ProblemDetail());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, offline.StatusCode);
    }

    [Fact]
    public async Task Khaidai_Admin_changes_the_slug_and_the_public_link_moves_with_it()
    {
        var star = await app.Arrange.Restaurant();
        var newSlug = $"star-{Guid.NewGuid():N}"[..16];
        var guest = app.NewGuestPhone();

        (await (await app.SignedInAdmin()).ChangeSlug(star.Slug, newSlug)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound, (await guest.OpenPublicPage(star.Slug)).StatusCode);
        Assert.Equal(newSlug, (await guest.PublicPage(newSlug)).Slug);
    }

    [Fact]
    public async Task A_slug_is_well_formed_and_no_other_Restaurants()
    {
        var star = await app.Arrange.Restaurant();
        var other = await app.Arrange.Restaurant();
        var admin = await app.SignedInAdmin();

        var taken = await admin.ChangeSlug(star.Slug, other.Slug);
        var malformed = await admin.ChangeSlug(star.Slug, "Star Kabab!");

        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("Another Restaurant has that slug.", await taken.ProblemDetail());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, malformed.StatusCode);
        Assert.Equal(star.Slug, (await app.NewGuestPhone().PublicPage(star.Slug)).Slug);
    }
}
