using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Table Messages: any Staff member sends a preset or a short text from a Table's card, and every phone at the Table
/// shows it, signed by the Restaurant. Guests read it but can't reply.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class TableMessageTests(KhaidaiApp app)
{
    [Fact]
    public async Task Every_phone_at_the_Table_hears_of_a_message_and_reads_it()
    {
        var (star, asha) = await AJoinedTable();
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        await using var rafisScreen = await rafi.OpenTableScreen(app, star.TableKey);
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        Assert.Empty(await rafi.TableMessages(star.TableKey));

        var sent = await waiter.SendPreset(await waiter.TableId(star), "FoodLate");

        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);
        Assert.Equal("table.order", await rafisScreen.NextHint());
        foreach (var phone in new[] { asha, rafi })
        {
            var message = Assert.Single(await phone.TableMessages(star.TableKey));
            Assert.Equal(("FoodLate", (string?)null, app.Clock.GetUtcNow()), (message.Preset, message.Text, message.SentAt));
        }
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Manager)]
    [InlineData(StaffRole.Owner)]
    public async Task Any_Role_sends_a_Table_Message(StaffRole role)
    {
        var (star, asha) = await AJoinedTable();
        var staff = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.NoContent, (await staff.SendPreset(await staff.TableId(star), "ComeToCounter")).StatusCode);

        Assert.Equal("ComeToCounter", Assert.Single(await asha.TableMessages(star.TableKey)).Preset);
    }

    [Fact]
    public async Task Staff_write_their_own_message_of_up_to_160_characters()
    {
        var (star, asha) = await AJoinedTable();
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        var tableId = await waiter.TableId(star);

        var tooLong = await waiter.SendText(tableId, new string('a', 161));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLong.StatusCode);
        Assert.Equal("A Table Message has at most 160 characters.", await tooLong.ProblemDetail());

        Assert.Equal(HttpStatusCode.NoContent, (await waiter.SendText(tableId, "  Your rice is on its way  ")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await waiter.SendText(tableId, new string('b', 160))).StatusCode);

        Assert.Equal(
            [(null, "Your rice is on its way"), (null, new string('b', 160))],
            (await asha.TableMessages(star.TableKey)).Select(m => (m.Preset, m.Text)));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "   ")]
    [InlineData("FoodLate", "And some text")]
    public async Task A_message_is_one_preset_or_some_text(string? preset, string? text)
    {
        var (star, _) = await AJoinedTable();
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);

        var refused = await waiter.SendTableMessage(await waiter.TableId(star), new TableMessageRequest(preset, text));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("Pick a preset message or write one.", await refused.ProblemDetail());
    }

    [Theory]
    [InlineData("Hurry")]
    [InlineData("1")]
    public async Task There_are_only_the_fixed_presets(string preset)
    {
        var (star, _) = await AJoinedTable();
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);

        var refused = await waiter.SendPreset(await waiter.TableId(star), preset);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
    }

    [Fact]
    public async Task A_Table_gets_at_most_5_messages_every_10_minutes()
    {
        var (star, asha) = await AJoinedTable();
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);
        var tableId = await waiter.TableId(star);
        (await waiter.SendPreset(tableId, "FoodLate")).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromMinutes(4));
        for (var i = 0; i < 4; i++)
        {
            (await waiter.SendText(tableId, $"Message {i + 2}")).EnsureSuccessStatusCode();
        }

        // Another Staff member is held to the same Table's limit.
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var sixth = await manager.SendPreset(tableId, "KitchenClosingSoon");

        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.Equal(
            "Table 7 was sent 5 Table Messages in the last 10 minutes. Wait 6 minutes before sending another.",
            await sixth.ProblemDetail());
        Assert.Equal(("TableMessagesPerTable", 360), (await sixth.Limit(), await sixth.RetryAfterSeconds()));
        Assert.Equal(5, (await asha.TableMessages(star.TableKey)).Count);

        // Once the first message is 10 minutes old, there is room for one more.
        app.Clock.Advance(TimeSpan.FromMinutes(6) - TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await manager.SendPreset(tableId, "KitchenClosingSoon")).StatusCode);
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.NoContent, (await manager.SendPreset(tableId, "KitchenClosingSoon")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await manager.SendPreset(tableId, "KitchenClosingSoon")).StatusCode);
    }

    [Fact]
    public async Task The_limit_counts_each_Table_on_its_own()
    {
        var (star, _) = await AJoinedTable();
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var patio = await owner.AddedTable("Patio 2");
        (await app.NewGuestPhone().EnterTableCode(patio.Key, patio.Code, "Nila")).EnsureSuccessStatusCode();
        var tableId = await owner.TableId(star);
        for (var i = 0; i < 5; i++)
        {
            (await owner.SendPreset(tableId, "FoodLate")).EnsureSuccessStatusCode();
        }

        Assert.Equal(HttpStatusCode.NoContent, (await owner.SendPreset(patio.Id, "FoodLate")).StatusCode);
    }

    [Fact]
    public async Task A_Table_with_no_phones_gets_no_message_to_greet_its_next_Guests()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000));
        var waiter = await app.SignedInStaff(star, StaffRole.Waiter);

        var refused = await waiter.SendPreset(await waiter.TableId(star), "KitchenClosingSoon");

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("No phone has joined Table 7 yet.", await refused.ProblemDetail());
        Assert.Empty(await (await app.SeatedGuestPhone(star, "Asha")).TableMessages(star.TableKey));
    }

    [Fact]
    public async Task Only_phones_that_entered_the_Table_Code_read_its_messages()
    {
        var (star, _) = await AJoinedTable();
        var stranger = app.NewGuestPhone();

        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.TableMessagesResponse(star.TableKey)).StatusCode);
    }

    [Fact]
    public async Task Another_Restaurants_Staff_cant_message_the_Table()
    {
        var (star, asha) = await AJoinedTable();
        var tableId = await (await app.SignedInStaff(star, StaffRole.Waiter)).TableId(star);
        var otherWaiter = await app.SignedInStaff(await app.Arrange.Restaurant(("Dal", 9_000)), StaffRole.Waiter);

        Assert.Equal(HttpStatusCode.NotFound, (await otherWaiter.SendPreset(tableId, "FoodLate")).StatusCode);
        Assert.Empty(await asha.TableMessages(star.TableKey));
    }

    [Fact]
    public async Task Messages_follow_their_Order_to_another_Table()
    {
        var (star, asha) = await AJoinedTable();
        await SendARound(star, asha);
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var patio = await (await app.SignedInStaff(star, StaffRole.Owner)).AddedTable("Patio 2");
        (await cashier.SendPreset(await cashier.TableId(star), "FoodLate")).EnsureSuccessStatusCode();

        (await cashier.MoveOrder(await cashier.TableId(star), patio.Id)).EnsureSuccessStatusCode();

        Assert.Equal("FoodLate", Assert.Single(await asha.TableMessages(patio.Key)).Preset);
    }

    [Fact]
    public async Task The_next_Guests_at_the_Table_start_with_no_messages()
    {
        var (star, asha) = await AJoinedTable();
        await SendARound(star, asha);
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var tableId = await cashier.TableId(star);
        (await cashier.SendPreset(tableId, "FoodLate")).EnsureSuccessStatusCode();

        (await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 35_000))).EnsureSuccessStatusCode();

        var next = await app.SeatedGuestPhone(star, "Nila");
        Assert.Empty(await next.TableMessages(star.TableKey));
    }

    private async Task SendARound(SeededRestaurant star, GuestPhone phone) =>
        (await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
        .EnsureSuccessStatusCode();

    private async Task<(SeededRestaurant Star, GuestPhone Asha)> AJoinedTable()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000));

        return (star, await app.SeatedGuestPhone(star, "Asha"));
    }
}
