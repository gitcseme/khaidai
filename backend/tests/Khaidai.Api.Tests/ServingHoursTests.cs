using System.Net;
using Khaidai.Api.Tests.Harness;
using static Khaidai.Api.Tests.Harness.MenuEditor;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Category's Serving Hours, such as breakfast from 7:00 to 11:00 in Bangladesh time: outside them, Guests at the
/// Table see its Menu Items greyed, "available from 7:00", and can't order them.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class ServingHoursTests(KhaidaiApp app)
{
    [Fact]
    public async Task Outside_its_Serving_Hours_a_Categorys_Menu_Items_show_when_they_are_available_and_cant_be_ordered()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var breakfast = await editor.AddedCategory("Breakfast", "07:00", "11:00");
        var mains = await editor.AddedCategory("Mains");
        var paratha = await editor.AddedItem(Item(breakfast.Id, "Paratha", 3_000));
        var kacchi = await editor.AddedItem(Item(mains.Id, "Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);

        app.MoveClockTo(new TimeOnly(12, 0));
        var menu = await phone.Menu(star.TableKey);
        var refused = await phone.SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(kacchi.Id, 1),
            new LineRequest(paratha.Id, 2));

        Assert.Equal(new ServingHoursDto("07:00", "11:00"), menu.Categories[0].ServingHours);
        Assert.Null(menu.Categories[1].ServingHours);
        Assert.Equal([("Paratha", "07:00"), ("Kacchi Biryani", null)], menu.Items.Select(i => (i.Name.En!, i.AvailableFrom)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("Paratha is available from 07:00.", await refused.ProblemDetail());

        app.MoveClockTo(new TimeOnly(7, 0));
        Assert.Null((await phone.Menu(star.TableKey)).Items[0].AvailableFrom);
        var sent = await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(paratha.Id, 2));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);

        app.MoveClockTo(new TimeOnly(11, 0));
        Assert.Equal("07:00", (await phone.Menu(star.TableKey)).Items[0].AvailableFrom);
    }

    [Theory]
    [InlineData("21:59", "22:00")]
    [InlineData("22:00", null)]
    [InlineData("23:30", null)]
    [InlineData("01:59", null)]
    [InlineData("02:00", "22:00")]
    public async Task Serving_Hours_can_run_past_midnight(string now, string? availableFrom)
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var lateNight = await editor.AddedCategory("Late night", "22:00", "02:00");
        await editor.AddedItem(Item(lateNight.Id, "Chicken Shawarma", 18_000));

        app.MoveClockTo(TimeOnly.Parse(now));

        Assert.Equal(availableFrom, Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items).AvailableFrom);
    }

    [Fact]
    public async Task A_Manager_changes_and_clears_a_Categorys_Serving_Hours()
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();
        var breakfast = await editor.AddedCategory("Breakfast");
        await editor.AddedItem(Item(breakfast.Id, "Paratha", 3_000));
        app.MoveClockTo(new TimeOnly(12, 0));

        var set = await editor.UpdateCategory(
            breakfast.Id,
            new CategoryRequest(new Bilingual("Breakfast", null), new ServingHoursDto("06:30", "10:30")));

        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal(new ServingHoursDto("06:30", "10:30"), (await editor.Menu()).Categories[0].ServingHours);
        Assert.Equal("06:30", Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items).AvailableFrom);
        Assert.Equal("Changed the Category Breakfast, served 06:30–10:30", (await editor.Edits())[0].What);

        var cleared = await editor.UpdateCategory(breakfast.Id, new CategoryRequest(new Bilingual("Breakfast", null)));

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Null((await editor.Menu()).Categories[0].ServingHours);
        Assert.Null(Assert.Single((await app.NewGuestPhone().Menu(star.TableKey)).Items).AvailableFrom);
    }

    [Theory]
    [InlineData("7:00", "11:00")]
    [InlineData("07:00", "24:00")]
    [InlineData("breakfast", "11:00")]
    [InlineData("07:00", "07:00")]
    public async Task Serving_Hours_that_make_no_sense_are_refused(string from, string until)
    {
        var star = await app.Arrange.Restaurant();
        var editor = (await app.SignedInStaff(star, StaffRole.Manager)).MenuEditor();

        var added = await editor.AddCategory(new CategoryRequest(new Bilingual("Breakfast", null), new ServingHoursDto(from, until)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, added.StatusCode);
        Assert.NotNull(await added.ProblemDetail());
        Assert.Empty((await editor.Menu()).Categories);
    }
}
