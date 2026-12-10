using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Guests can't flood the Kitchen or a Table: a phone sends at most 1 Round every 30 seconds, a Round has at most
/// 30 lines and a quantity of 20 per line, and at most 15 phones join an Order. Each limit says so in words.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class SpamLimitTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_phone_waits_30_seconds_between_Rounds()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);
        var line = new LineRequest(star.Items["Kacchi Biryani"], 1);
        (await phone.SendRound(star.TableKey, Guid.NewGuid(), line)).EnsureSuccessStatusCode();

        app.Clock.Advance(TimeSpan.FromSeconds(10));
        var tooSoon = await phone.SendRound(star.TableKey, Guid.NewGuid(), line);

        Assert.Equal(HttpStatusCode.TooManyRequests, tooSoon.StatusCode);
        Assert.Equal("You just sent a Round. Wait 20 seconds before sending another.", await tooSoon.ProblemDetail());
        Assert.Equal(20, await tooSoon.RetryAfterSeconds());
        Assert.Equal("RoundsPerPhone", await tooSoon.Limit());

        app.Clock.Advance(TimeSpan.FromSeconds(20));
        var later = await phone.SendRound(star.TableKey, Guid.NewGuid(), line);

        Assert.Equal(HttpStatusCode.Created, later.StatusCode);
    }

    [Fact]
    public async Task The_wait_is_kept_per_phone_and_network()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = (await app.SeatedGuestPhone(star)).FromAddress("203.0.113.7");
        var line = new LineRequest(star.Items["Kacchi Biryani"], 1);
        (await phone.SendRound(star.TableKey, Guid.NewGuid(), line)).EnsureSuccessStatusCode();

        var sameNetwork = await phone.SendRound(star.TableKey, Guid.NewGuid(), line);
        var otherNetwork = await phone.FromAddress("198.51.100.4").SendRound(star.TableKey, Guid.NewGuid(), line);

        Assert.Equal(HttpStatusCode.TooManyRequests, sameNetwork.StatusCode);
        Assert.Equal(HttpStatusCode.Created, otherNetwork.StatusCode);
    }

    [Fact]
    public async Task Resending_a_Round_after_a_dropped_connection_is_never_too_soon()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);
        var roundId = Guid.NewGuid();
        var line = new LineRequest(star.Items["Kacchi Biryani"], 1);
        (await phone.SendRound(star.TableKey, roundId, line)).EnsureSuccessStatusCode();

        var retry = await phone.SendRound(star.TableKey, roundId, line);

        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    [Fact]
    public async Task A_Round_the_kitchen_couldnt_take_doesnt_make_the_phone_wait()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 8_000));
        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        (await kitchen.MarkSoldOut(star.Items["Borhani"])).EnsureSuccessStatusCode();
        var phone = await app.SeatedGuestPhone(star);

        var refused = await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Borhani"], 1));
        var changed = await phone.SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(star.Items["Kacchi Biryani"], 1));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(HttpStatusCode.Created, changed.StatusCode);
    }

    [Fact]
    public async Task A_Round_has_at_most_30_lines()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);
        var line = new LineRequest(star.Items["Kacchi Biryani"], 1);

        var tooLong = await phone.SendRound(star.TableKey, Guid.NewGuid(), Enumerable.Repeat(line, 31).ToArray());
        var longest = await phone.SendRound(star.TableKey, Guid.NewGuid(), Enumerable.Repeat(line, 30).ToArray());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLong.StatusCode);
        Assert.Equal("A Round has at most 30 lines. Send the rest in another Round.", await tooLong.ProblemDetail());
        Assert.Equal("LinesPerRound", await tooLong.Limit());
        Assert.Equal(HttpStatusCode.Created, longest.StatusCode);
    }

    [Fact]
    public async Task A_line_has_a_quantity_of_at_most_20()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var phone = await app.SeatedGuestPhone(star);

        var tooMany = await phone.SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(star.Items["Kacchi Biryani"], 21));
        var most = await phone.SendRound(
            star.TableKey,
            Guid.NewGuid(),
            new LineRequest(star.Items["Kacchi Biryani"], 20));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooMany.StatusCode);
        Assert.Equal("A line has a quantity of at most 20.", await tooMany.ProblemDetail());
        Assert.Equal("QuantityPerLine", await tooMany.Limit());
        Assert.Equal(HttpStatusCode.Created, most.StatusCode);
    }

    [Fact]
    public async Task Staff_sending_for_Guests_arent_held_to_the_Guests_limits()
    {
        var star = await app.Arrange.Restaurant(("Naan", 3_000));
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        var tableId = await waiter.TableId(star);
        var naan = new LineRequest(star.Items["Naan"], 25);

        var first = await waiter.SendRoundForGuests(tableId, Guid.NewGuid(), naan);
        var second = await waiter.SendRoundForGuests(tableId, Guid.NewGuid(), Enumerable.Repeat(naan, 31).ToArray());

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task At_most_15_phones_join_an_Order_and_a_removed_one_frees_its_place()
    {
        var star = await app.Arrange.Restaurant();
        var code = await app.TableCode(star);
        var phones = new List<GuestPhone>();
        for (var i = 1; i <= 15; i++)
        {
            var phone = app.NewGuestPhone();
            (await phone.EnterTableCode(star.TableKey, code, $"Guest {i}")).EnsureSuccessStatusCode();
            phones.Add(phone);
        }

        var sixteenth = app.NewGuestPhone();
        var full = await sixteenth.EnterTableCode(star.TableKey, code, "Guest 16");
        var renamed = await phones[0].EnterTableCode(star.TableKey, code, "Asha");

        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);
        Assert.Equal(
            "15 phones have joined this Table already. Share a phone with someone at the Table.",
            await full.ProblemDetail());
        Assert.Equal("PhonesPerOrder", await full.Limit());
        Assert.False(await sixteenth.IsJoined(star.TableKey));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var tableId = await cashier.TableId(star);
        var guest15 = (await cashier.JoinedPhones(tableId)).Single(p => p.Name == "Guest 15");
        (await (await cashier.SteppedUp()).RemovePhone(tableId, guest15.Id, "Left the Table"))
            .EnsureSuccessStatusCode();

        var freed = await sixteenth.EnterTableCode(star.TableKey, code, "Guest 16");

        Assert.Equal(HttpStatusCode.OK, freed.StatusCode);
    }
}
