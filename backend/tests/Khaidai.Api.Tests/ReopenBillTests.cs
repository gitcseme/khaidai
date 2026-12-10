using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Manager reopens a paid Bill to correct a mistake, with a reason and the PIN again. It keeps its number; its
/// Payments no longer count, and the Cashier settles it again. The Table stays free for its next Guests meanwhile.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class ReopenBillTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_reopened_Bill_keeps_its_number_and_is_owed_again_in_full()
    {
        var (star, _, manager, tableId) = await ATableThatPaidTk840();
        var codeAfterPaying = await app.TableCode(star);
        var orderId = (await manager.TableOrder(tableId)).LastPaidBill!.OrderId;

        var reopened = await (await manager.SteppedUp()).ReopenBill(orderId, "Paid by card, not cash");

        Assert.Equal(HttpStatusCode.NoContent, reopened.StatusCode);
        var bill = await manager.OrderBill(orderId);
        Assert.Equal((84_000L, 0L, 84_000L), (bill.Bill.TotalPoisha, bill.PaidPoisha, bill.OwedPoisha));
        Assert.Empty(bill.Payments);
        var table = await manager.TableOrder(tableId);
        Assert.Equal([(orderId, 1)], table.ReopenedBills!.Select(b => (b.OrderId, b.Number)));
        Assert.Null(table.LastPaidBill);
        Assert.Equal(codeAfterPaying, await app.TableCode(star));
    }

    [Fact]
    public async Task Settled_again_it_keeps_its_number_and_its_correction()
    {
        var (star, asha, manager, tableId) = await ATableThatPaidTk840();
        var orderId = (await manager.TableOrder(tableId)).LastPaidBill!.OrderId;
        var firstPaidAt = (await asha.PaidBill(star.TableKey)).PaidAt;
        app.Clock.Advance(TimeSpan.FromMinutes(20));
        await manager.SteppedUp();
        (await manager.ReopenBill(orderId, "Forgot the Discount")).EnsureSuccessStatusCode();
        (await manager.ApplyDiscount(orderId, new DiscountRequest(null, 4_000, "Regular"))).EnsureSuccessStatusCode();

        var settled = await manager.RecordOrderPayment(orderId, new PaymentRequest("Card", 80_000)).Recorded();

        Assert.Equal((true, 1, 0L), (settled.Paid, settled.BillNumber, settled.OwedPoisha));
        var paid = await asha.PaidBill(star.TableKey);
        Assert.Equal(
            (1, firstPaidAt, 4_000L, 80_000L),
            (paid.Number, paid.PaidAt, paid.DiscountPoisha, paid.TotalPoisha));
        Assert.Equal([("Card", 80_000L)], paid.Payments.Select(p => (p.Method, p.AmountPoisha)));
        var table = await manager.TableOrder(tableId);
        Assert.Equal(new TableBillRefDto(orderId, 1), table.LastPaidBill);
        Assert.Empty(table.ReopenedBills!);

        // The Restaurant's next paid Bill takes the next number: reopening took none.
        await manager.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));
        var next = await manager.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();
        Assert.Equal(2, next.BillNumber);
    }

    [Fact]
    public async Task Reopening_needs_the_PIN_again_and_a_reason()
    {
        var (_, _, manager, tableId) = await ATableThatPaidTk840();
        var orderId = (await manager.TableOrder(tableId)).LastPaidBill!.OrderId;

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.ReopenBill(orderId, "Wrong method")).StatusCode);
        Assert.Equal(
            HttpStatusCode.UnprocessableEntity,
            (await (await manager.SteppedUp()).ReopenBill(orderId, "")).StatusCode);
    }

    [Fact]
    public async Task Only_a_paid_Bill_is_reopened()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var manager = await (await app.SignedInStaff(star, StaffRole.Manager)).SteppedUp();
        var tableId = await manager.TableId(star);
        await manager.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));
        var orderId = await manager.OpenOrderId(tableId);

        Assert.Equal(HttpStatusCode.Conflict, (await manager.ReopenBill(orderId, "Mistake")).StatusCode);

        (await manager.ClearTable(tableId, "Walk-out")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await manager.ReopenBill(orderId, "Mistake")).StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Waiter)]
    public async Task Only_Managers_and_Owners_reopen_a_Bill(StaffRole role)
    {
        var (star, _, manager, tableId) = await ATableThatPaidTk840();
        var orderId = (await manager.TableOrder(tableId)).LastPaidBill!.OrderId;
        var other = await (await app.SignedInStaff(star, role)).SteppedUp();

        Assert.Equal(HttpStatusCode.Forbidden, (await other.ReopenBill(orderId, "Mistake")).StatusCode);
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha, StaffDevice Manager, Guid TableId)>
        ATableThatPaidTk840()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 2)))
            .EnsureSuccessStatusCode();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await manager.TableId(star);
        await manager.RecordPayment(tableId, new PaymentRequest("Cash", 84_000)).Recorded();

        return (star, asha, manager, tableId);
    }
}
