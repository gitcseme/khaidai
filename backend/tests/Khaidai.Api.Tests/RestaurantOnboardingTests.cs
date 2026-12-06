using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

[Collection(nameof(KhaidaiCollection))]
public sealed class RestaurantOnboardingTests(KhaidaiApp app)
{
    [Fact]
    public async Task Khaidai_Admin_creates_a_Restaurant_and_its_first_Owner_who_claims_it_by_choosing_a_PIN()
    {
        var admin = await app.SignedInAdmin();
        var slug = NewSlug();
        var phone = NewPhone();

        var created = await admin.CreateRestaurant(slug, "Karim", phone);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(slug, (await created.Content.ReadFromJsonAsync<RestaurantCreatedDto>())!.Slug);

        var karimsPhone = app.NewStaffDevice();
        Assert.Equal(HttpStatusCode.OK, (await karimsPhone.ChoosePin(phone, "4821")).StatusCode);
        var me = await karimsPhone.Me();
        Assert.Equal("Karim", me.Name);
        Assert.Equal(slug, me.RestaurantSlug);
        Assert.Equal(["Owner"], me.Roles);
    }

    [Fact]
    public async Task The_first_Owner_has_24_hours_to_claim_the_account()
    {
        var admin = await app.SignedInAdmin();
        var phone = NewPhone();
        (await admin.CreateRestaurant(NewSlug(), "Karim", phone)).EnsureSuccessStatusCode();

        app.Clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.Forbidden, (await app.NewStaffDevice().ChoosePin(phone, "4821")).StatusCode);
    }

    [Theory]
    [InlineData("Star-Kabab")]
    [InlineData("star kabab")]
    [InlineData("star_kabab")]
    [InlineData("-star-kabab")]
    [InlineData("star-kabab-")]
    [InlineData("star--kabab")]
    [InlineData("sk")]
    public async Task A_slug_is_lowercase_letters_and_digits_joined_by_single_hyphens(string slug)
    {
        var admin = await app.SignedInAdmin();

        var response = await admin.CreateRestaurant(slug, "Karim", NewPhone());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task A_slug_belongs_to_one_Restaurant()
    {
        var admin = await app.SignedInAdmin();
        var slug = NewSlug();
        (await admin.CreateRestaurant(slug, "Karim", NewPhone())).EnsureSuccessStatusCode();

        var response = await admin.CreateRestaurant(slug, "Salma", NewPhone());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task An_Owner_whose_phone_number_is_already_Staff_somewhere_creates_nothing()
    {
        var admin = await app.SignedInAdmin();
        var phone = NewPhone();
        (await admin.CreateRestaurant(NewSlug(), "Karim", phone)).EnsureSuccessStatusCode();
        var slug = NewSlug();

        var taken = await admin.CreateRestaurant(slug, "Karim", phone);
        var retried = await admin.CreateRestaurant(slug, "Salma", NewPhone());

        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
    }

    [Theory]
    [InlineData("", "স্টার কাবাব", "Karim", "01712345678")]
    [InlineData("Star Kabab", " ", "Karim", "01712345678")]
    [InlineData("Star Kabab", "স্টার কাবাব", "", "01712345678")]
    [InlineData("Star Kabab", "স্টার কাবাব", "Karim", "1234")]
    public async Task A_Restaurant_needs_both_names_and_an_Owner_with_a_name_and_a_mobile_number(
        string nameEn,
        string nameBn,
        string ownerName,
        string ownerPhone)
    {
        var admin = await app.SignedInAdmin();

        var response = await admin.CreateRestaurant(NewSlug(), ownerName, ownerPhone, nameEn, nameBn);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Only_Khaidai_Admin_creates_Restaurants()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var request = new CreateRestaurantRequest("Moon", "মুন", NewSlug(), new NewOwnerRequest("Karim", NewPhone()));

        var asOwner = await owner.Http.PostAsJsonAsync(AdminDevice.RestaurantsPath, request);
        var asNobody = await app.NewAdminDevice().Http.PostAsJsonAsync(AdminDevice.RestaurantsPath, request);

        Assert.Equal(HttpStatusCode.Unauthorized, asOwner.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, asNobody.StatusCode);
    }

    private static string NewSlug() => $"star-kabab-{Guid.NewGuid().ToString("N")[..8]}";

    private static string NewPhone() => $"018{Random.Shared.Next(0, 100_000_000):D8}";
}
