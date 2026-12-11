using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Khaidai Admin keeps the Area list (city › area) that Restaurants pick from and Guests filter the finder by;
/// anyone may read it.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class AreaTests(KhaidaiApp app)
{
    [Fact]
    public async Task Khaidai_Admin_adds_Areas_and_anyone_reads_the_list_by_city_then_area()
    {
        var admin = await app.SignedInAdmin();
        var city = Unique("Dhaka");

        await admin.AddedArea(city, "ঢাকা", "Gulshan", "গুলশান");
        var dhanmondi = await admin.AddedArea(city, "ঢাকা", "Dhanmondi", "ধানমন্ডি");

        var areas = (await app.NewGuestPhone().Areas()).Where(a => a.City.En == city).ToList();

        Assert.Equal(["Dhanmondi", "Gulshan"], areas.Select(a => a.Name.En));
        Assert.Equal(new AreaDto(dhanmondi.Id, new Bilingual(city, "ঢাকা"), new Bilingual("Dhanmondi", "ধানমন্ডি")), areas[0]);
    }

    [Fact]
    public async Task An_area_of_a_city_is_on_the_list_once()
    {
        var admin = await app.SignedInAdmin();
        var city = Unique("Dhaka");
        await admin.AddedArea(city, "ঢাকা", "Uttara", "উত্তরা");

        var again = await admin.AddArea(city, "ঢাকা", " Uttara ", "উত্তরা");

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal($"{city} › Uttara is on the list already.", await again.ProblemDetail());
    }

    [Fact]
    public async Task An_Area_needs_its_city_and_name_in_both_languages()
    {
        var admin = await app.SignedInAdmin();

        var response = await admin.AddArea(Unique("Dhaka"), "ঢাকা", "Banani", " ");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("An Area needs its city and its name in both Bangla and English.", await response.ProblemDetail());
    }

    [Fact]
    public async Task Khaidai_Admin_corrects_an_Area()
    {
        var admin = await app.SignedInAdmin();
        var city = Unique("Chattogram");
        var area = await admin.AddedArea(city, "চট্টগ্রাম", "Nasirabd", "নাসিরাবাদ");

        (await admin.ChangeArea(area.Id, city, "চট্টগ্রাম", "Nasirabad", "নাসিরাবাদ")).EnsureSuccessStatusCode();

        Assert.Equal("Nasirabad", (await app.NewGuestPhone().Areas()).Single(a => a.Id == area.Id).Name.En);
    }

    [Fact]
    public async Task Khaidai_Admin_removes_an_Area_no_Restaurant_is_in()
    {
        var admin = await app.SignedInAdmin();
        var area = await admin.AddedArea(Unique("Sylhet"), "সিলেট", "Zindabazar", "জিন্দাবাজার");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.RemoveArea(area.Id)).StatusCode);
        Assert.DoesNotContain(await app.NewGuestPhone().Areas(), a => a.Id == area.Id);
    }

    [Fact]
    public async Task Only_Khaidai_Admin_changes_the_Area_list()
    {
        var star = await app.Arrange.Restaurant();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);

        var response = await owner.Http.PostAreaAsync(Unique("Dhaka"), "ঢাকা", "Mirpur", "মিরপুর");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>The Area list is shared by every test, so each test's city is its own.</summary>
    private static string Unique(string city) => $"{city} {Guid.NewGuid():N}"[..(city.Length + 9)];
}
