using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Cashier settles the Bill with one or more Payments, each cash or card with an amount; the Bill is paid when they
/// reach its total. A Bill over Tk 25,000 needs the buyer's name and BIN, and any Bill may carry the VAT challan
/// number.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class PaymentTests(KhaidaiApp app)
{
    [Fact]
    public async Task One_cash_Payment_of_the_total_pays_the_Bill()
    {
        var (_, cashier, tableId) = await ATableThatOrdered(("Kacchi Biryani", 42_000));

        var result = await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        Assert.Equal((true, 0L, 1), (result.Paid, result.OwedPoisha, result.BillNumber));
    }

    [Fact]
    public async Task Cash_and_card_add_up_until_they_reach_the_total()
    {
        var (_, cashier, tableId) = await ATableThatOrdered(("Kacchi Biryani", 42_000), ("Borhani", 12_000));

        var cash = await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 20_000)).Recorded();

        Assert.Equal((false, 34_000L, (int?)null, (string?)null), (cash.Paid, cash.OwedPoisha, cash.BillNumber, cash.NewTableCode));
        var bill = await cashier.StaffBill(tableId);
        Assert.Equal((54_000L, 20_000L, 34_000L), (bill.Bill.TotalPoisha, bill.PaidPoisha, bill.OwedPoisha));
        Assert.Equal(
            [("Cash", 20_000L, "Rina")],
            bill.Payments.Select(p => (p.Method, p.AmountPoisha, p.By)));

        var card = await cashier.RecordPayment(tableId, new PaymentRequest("Card", 34_000)).Recorded();

        Assert.Equal((true, 0L, 1), (card.Paid, card.OwedPoisha, card.BillNumber));
    }

    [Fact]
    public async Task A_Payment_is_more_than_nothing_and_no_more_than_what_is_still_owed()
    {
        var (_, cashier, tableId) = await ATableThatOrdered(("Kacchi Biryani", 42_000));

        var none = await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 0));
        var tooMuch = await cashier.RecordPayment(tableId, new PaymentRequest("Card", 42_100));
        var cheque = await cashier.RecordPayment(tableId, new PaymentRequest("Cheque", 42_000));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, none.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooMuch.StatusCode);
        Assert.Equal("Tk 420 is still owed; a Payment can't be more.", await tooMuch.ProblemDetail());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cheque.StatusCode);
        Assert.Equal(42_000L, (await cashier.StaffBill(tableId)).OwedPoisha);
    }

    [Fact]
    public async Task A_Table_with_no_open_Order_has_nothing_to_pay()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var tableId = await cashier.TableId(star);

        var refused = await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000));

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("Table 7 has no open Order to pay.", await refused.ProblemDetail());
    }

    [Fact]
    public async Task A_Bill_over_Tk_25000_is_paid_only_with_the_buyers_name_and_BIN()
    {
        var (_, cashier, tableId) = await ATableThatOrdered(("Wedding platter", 2_600_000));
        Assert.True((await cashier.StaffBill(tableId)).BuyerRequired);

        // A part payment needs nothing yet; the Payment that settles the Bill does.
        await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 100_000)).Recorded();
        var noBuyer = await cashier.RecordPayment(tableId, new PaymentRequest("Card", 2_500_000));
        var badBin = await cashier.RecordPayment(
            tableId,
            new PaymentRequest("Card", 2_500_000, BuyerName: "Rahman Traders", BuyerBin: "12-34"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, noBuyer.StatusCode);
        Assert.Equal("A Bill over Tk 25,000 needs the buyer's name and BIN.", await noBuyer.ProblemDetail());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badBin.StatusCode);
        Assert.Equal("A BIN is 9 or 13 digits.", await badBin.ProblemDetail());
        Assert.Equal(2_500_000L, (await cashier.StaffBill(tableId)).OwedPoisha);

        var paid = await cashier.RecordPayment(
                tableId,
                new PaymentRequest("Card", 2_500_000, "VC-2026-118", "Rahman Traders", "0012345670101"))
            .Recorded();

        Assert.True(paid.Paid);
    }

    [Fact]
    public async Task Bills_up_to_Tk_25000_need_no_buyer()
    {
        var (_, cashier, tableId) = await ATableThatOrdered(("Wedding platter", 2_500_000));

        Assert.False((await cashier.StaffBill(tableId)).BuyerRequired);
        Assert.True((await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 2_500_000)).Recorded()).Paid);
    }

    [Theory]
    [InlineData(StaffRole.Kitchen)]
    [InlineData(StaffRole.Waiter)]
    public async Task Only_Cashiers_and_Managers_record_Payments(StaffRole role)
    {
        var (star, _, tableId) = await ATableThatOrdered(("Kacchi Biryani", 42_000));
        var staff = await app.SignedInStaff(star, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.RecordPayment(tableId, new PaymentRequest("Cash", 42_000))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.StaffBillResponse(tableId)).StatusCode);
    }

    [Fact]
    public async Task Another_Restaurants_Table_is_not_found()
    {
        var (_, _, tableId) = await ATableThatOrdered(("Kacchi Biryani", 42_000));
        var other = await app.Arrange.Restaurant(("Dal", 9_000));
        var otherCashier = await app.SignedInStaff(other, StaffRole.Cashier);

        Assert.Equal(HttpStatusCode.NotFound, (await otherCashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherCashier.StaffBillResponse(tableId)).StatusCode);
    }

    /// <summary>A Restaurant with no VAT or service charge whose Table 7 ordered one of each item.</summary>
    private async Task<(SeededRestaurant Star, StaffDevice Cashier, Guid TableId)> ATableThatOrdered(
        params (string Name, long PricePoisha)[] items)
    {
        var star = await app.Arrange.Restaurant(items);
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var tableId = await cashier.TableId(star);
        await cashier.Ordered(tableId, items.Select(i => new LineRequest(star.Items[i.Name], 1)).ToArray());

        return (star, cashier, tableId);
    }
}
