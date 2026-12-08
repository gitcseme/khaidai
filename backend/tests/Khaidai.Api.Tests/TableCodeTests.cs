using System.Net;
using System.Net.Http.Json;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Only people seated at a Table order to it: a phone enters the Table Code Staff tell them before it joins the
/// Table, and guessing is limited to 5 wrong tries, then 5 minutes' wait.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class TableCodeTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_phone_that_hasnt_entered_the_Table_Code_cant_send_a_Round()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = app.NewGuestPhone();

        var sent = await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));

        Assert.Equal(HttpStatusCode.Forbidden, sent.StatusCode);
        Assert.Equal("Enter the Table Code first. Ask Staff for it.", await sent.ProblemDetail());
        Assert.False(await phone.IsJoined(star.TableKey));
        await using var kitchen = await app.OpenKitchenScreen(star);
        Assert.Empty(await kitchen.Rounds());
    }

    [Fact]
    public async Task A_phone_that_enters_the_Table_Code_joins_the_Table_and_sends_Rounds()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = app.NewGuestPhone();

        var joined = await phone.EnterTableCode(star.TableKey, await app.TableCode(star));

        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.True((await joined.Content.ReadFromJsonAsync<JoinedDto>())!.Joined);
        Assert.True(await phone.IsJoined(star.TableKey));
        var sent = await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
    }

    [Fact]
    public async Task A_wrong_Table_Code_says_how_many_tries_are_left()
    {
        var star = await app.Arrange.Restaurant();
        var phone = app.NewGuestPhone();
        var wrong = WrongCode(await app.TableCode(star));

        var first = await phone.EnterTableCode(star.TableKey, wrong);
        var second = await phone.EnterTableCode(star.TableKey, wrong);

        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal("Wrong Table Code. Ask Staff for it.", await first.ProblemDetail());
        Assert.Equal(4, await first.TriesLeft());
        Assert.Equal(3, await second.TriesLeft());
        Assert.False(await phone.IsJoined(star.TableKey));
    }

    [Fact]
    public async Task Five_wrong_Table_Codes_make_the_phone_wait_5_minutes_even_for_the_right_one()
    {
        var star = await app.Arrange.Restaurant();
        var phone = app.NewGuestPhone();
        var code = await app.TableCode(star);

        for (var i = 0; i < 4; i++)
        {
            await phone.EnterTableCode(star.TableKey, WrongCode(code));
        }

        var fifth = await phone.EnterTableCode(star.TableKey, WrongCode(code));

        Assert.Equal(HttpStatusCode.Locked, fifth.StatusCode);
        Assert.Equal("Too many wrong Table Codes. Wait 5 minutes or ask Staff.", await fifth.ProblemDetail());
        Assert.Equal(app.Clock.GetUtcNow().AddMinutes(5), await fifth.LockedUntil());

        app.Clock.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(HttpStatusCode.Locked, (await phone.EnterTableCode(star.TableKey, code)).StatusCode);
        Assert.False(await phone.IsJoined(star.TableKey));

        app.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await phone.EnterTableCode(star.TableKey, code)).StatusCode);
    }

    [Fact]
    public async Task Another_phones_wrong_tries_dont_count_against_this_one()
    {
        var star = await app.Arrange.Restaurant();
        var guesser = app.NewGuestPhone();
        var code = await app.TableCode(star);
        for (var i = 0; i < 5; i++)
        {
            await guesser.EnterTableCode(star.TableKey, WrongCode(code));
        }

        var other = app.NewGuestPhone();

        Assert.Equal(4, await (await other.EnterTableCode(star.TableKey, WrongCode(code))).TriesLeft());
        Assert.Equal(HttpStatusCode.OK, (await other.EnterTableCode(star.TableKey, code)).StatusCode);
    }

    [Fact]
    public async Task A_joined_phone_stays_joined_after_a_refresh_that_lost_its_cookie()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);

        // The browser dropped the cookie; the app sends the token it mirrored in local storage.
        var refreshed = app.SamePhoneWithoutCookies(await phone.DeviceToken());

        Assert.True(await refreshed.IsJoined(star.TableKey));
        var sent = await refreshed.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
    }

    [Fact]
    public async Task Entering_the_Table_Code_again_on_a_joined_phone_changes_nothing()
    {
        var star = await app.Arrange.Restaurant();
        var phone = await app.SeatedGuestPhone(star);

        var again = await phone.EnterTableCode(star.TableKey, await app.TableCode(star));

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.True(await phone.IsJoined(star.TableKey));
    }

    [Fact]
    public async Task Joining_one_Table_doesnt_join_another()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var moon = await app.Arrange.Restaurant(("Dal", 9_000));
        var phone = await app.SeatedGuestPhone(star);

        Assert.False(await phone.IsJoined(moon.TableKey));
        var sent = await phone.SendRound(moon.TableKey, Guid.NewGuid(), new LineRequest(moon.Items["Dal"], 1));
        Assert.Equal(HttpStatusCode.Forbidden, sent.StatusCode);

        // Another Restaurant's Table Code doesn't join this Table, unless the two happen to be the same.
        var starCode = await app.TableCode(star);
        if (starCode != await app.TableCode(moon))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await phone.EnterTableCode(moon.TableKey, starCode)).StatusCode);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("12")]
    [InlineData("12345")]
    [InlineData("abcd")]
    public async Task Something_that_isnt_4_digits_isnt_counted_as_a_try(string notACode)
    {
        var star = await app.Arrange.Restaurant();
        var phone = app.NewGuestPhone();

        var entered = await phone.EnterTableCode(star.TableKey, notACode);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, entered.StatusCode);
        Assert.Equal("A Table Code is 4 digits.", await entered.ProblemDetail());
        var wrong = await phone.EnterTableCode(star.TableKey, WrongCode(await app.TableCode(star)));
        Assert.Equal(4, await wrong.TriesLeft());
    }

    /// <summary>A 4-digit code that isn't <paramref name="code"/>.</summary>
    private static string WrongCode(string code) => ((int.Parse(code) + 1) % 10_000).ToString("D4");
}
