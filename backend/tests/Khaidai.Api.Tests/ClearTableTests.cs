using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Manager Clears a Table after a walk-out or a test Order: the Order closes without payment and without a Bill
/// number, for a reason and with the PIN again, and the Table starts a new visit with a new Table Code.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class ClearTableTests(KhaidaiApp app)
{
    [Fact]
    public async Task Clearing_closes_the_Order_unpaid_and_the_Table_gets_a_new_Table_Code()
    {
        var (star, asha, manager, tableId) = await ATableThatOrdered();
        var oldCode = await app.TableCode(star);
        await using var screen = await asha.OpenTableScreen(app, star.TableKey);
        await using var kitchen = await app.OpenKitchenScreen(star);

        var cleared = await (await manager.SteppedUp()).ClearTable(tableId, "Walk-out");

        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Equal("table.order", await screen.NextHint());
        Assert.NotEqual(oldCode, await app.TableCode(star));
        Assert.False(await asha.IsJoined(star.TableKey));
        Assert.Equal(HttpStatusCode.NotFound, (await asha.PaidBillResponse(star.TableKey)).StatusCode);
        Assert.Null((await manager.TableOrder(tableId)).OrderId);
        Assert.Empty(await kitchen.Rounds());
    }

    [Fact]
    public async Task A_cleared_Table_takes_no_Bill_number_so_the_next_paid_Bill_takes_the_next_one()
    {
        var (star, _, manager, tableId) = await ATableThatOrdered();
        (await (await manager.SteppedUp()).ClearTable(tableId, "Test Order")).EnsureSuccessStatusCode();

        await manager.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));
        var paid = await manager.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        Assert.Equal(1, paid.BillNumber);
        Assert.Equal(1, (await manager.TableOrder(tableId)).LastPaidBill?.Number);
    }

    [Fact]
    public async Task Clearing_needs_the_PIN_again_and_a_reason()
    {
        var (_, _, manager, tableId) = await ATableThatOrdered();

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.ClearTable(tableId, "Walk-out")).StatusCode);
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await (await manager.SteppedUp()).ClearTable(tableId, "  ")).StatusCode);
    }

    [Fact]
    public async Task A_Table_with_no_open_Order_has_nothing_to_clear()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        var refused = await (await manager.SteppedUp()).ClearTable(await manager.TableId(star), "Walk-out");

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Kitchen)]
    public async Task Only_Managers_and_Owners_clear_a_Table(StaffRole role)
    {
        var (star, _, _, tableId) = await ATableThatOrdered();
        var other = await (await app.SignedInStaff(star, role)).SteppedUp();

        Assert.Equal(HttpStatusCode.Forbidden, (await other.ClearTable(tableId, "Walk-out")).StatusCode);
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha, StaffDevice Manager, Guid TableId)> ATableThatOrdered()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        return (star, asha, manager, await manager.TableId(star));
    }
}
