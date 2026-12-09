using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Paying the Bill closes the Order and frees the Table with a new Table Code. Every phone of the visit is told, keeps
/// the paid Bill read-only, and is no longer linked to the Table: a new scan needs the new code and starts a fresh
/// Order.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class OrderClosingTests(KhaidaiApp app)
{
    [Fact]
    public async Task Paying_tells_every_phone_and_unlinks_it_from_the_Table()
    {
        var (star, asha, cashier, tableId) = await ATableThatOrdered();
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        await using var rafisScreen = await rafi.OpenTableScreen(app, star.TableKey);

        await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        Assert.Equal("table.order", await rafisScreen.NextHint());
        foreach (var phone in new[] { asha, rafi })
        {
            Assert.False(await phone.IsJoined(star.TableKey));
            Assert.Equal(HttpStatusCode.Forbidden, (await phone.TableOrderResponse(star.TableKey)).StatusCode);
            Assert.Equal(
                HttpStatusCode.Forbidden,
                (await phone.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1))).StatusCode);
        }
    }

    [Fact]
    public async Task The_Table_gets_a_new_Table_Code_and_the_old_one_no_longer_joins()
    {
        var (star, _, cashier, tableId) = await ATableThatOrdered();
        var oldCode = await app.TableCode(star);

        var paid = await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        var newCode = await app.TableCode(star);
        Assert.NotEqual(oldCode, newCode);
        Assert.Equal(newCode, paid.NewTableCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await app.NewGuestPhone().EnterTableCode(star.TableKey, oldCode)).StatusCode);
    }

    [Fact]
    public async Task Every_phone_of_the_visit_keeps_the_paid_Bill()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 12_000));
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        (await owner.ChangeBillSettings(15, pricesIncludeVat: false, serviceChargePercent: 10, bin: "0001234560101"))
            .EnsureSuccessStatusCode();
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        (await asha.SendRound(
                star.TableKey,
                Guid.NewGuid(),
                new LineRequest(star.Items["Kacchi Biryani"], 2),
                new LineRequest(star.Items["Borhani"], 1)))
            .EnsureSuccessStatusCode();
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        var tableId = await cashier.TableId(star);

        // 960 + 96 service charge = 1,056; VAT 15% = 158.40; 1,214.40 rounded down to 1,214.
        await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 50_000)).Recorded();
        await cashier.RecordPayment(tableId, new PaymentRequest("Card", 71_400, VatChallanNumber: "VC-118")).Recorded();
        var paidAt = app.Clock.GetUtcNow();

        // A later change to Settings never changes a paid Bill.
        (await owner.ChangeBillSettings(5, pricesIncludeVat: true, serviceChargePercent: 0)).EnsureSuccessStatusCode();

        var bill = await rafi.PaidBill(star.TableKey);
        Assert.Equal(
            await (await rafi.PaidBillResponse(star.TableKey)).Content.ReadAsStringAsync(),
            await (await asha.PaidBillResponse(star.TableKey)).Content.ReadAsStringAsync());
        Assert.Equal(
            (1, paidAt, "Star Kabab", "0001234560101", "VC-118", (string?)null, (string?)null),
            (bill.Number, bill.PaidAt, bill.Restaurant.En, bill.RestaurantBin, bill.VatChallanNumber, bill.BuyerName,
                bill.BuyerBin));
        Assert.Equal(
            [
                ("Kacchi Biryani", 2, 42_000L, 42_000L, 15, 12_600L, 96_600L),
                ("Borhani", 1, 12_000L, 12_000L, 15, 1_800L, 13_800L),
            ],
            bill.Lines.Select(l => (l.Name.En!, l.Quantity, l.UnitPricePoisha, l.UnitPriceBeforeVatPoisha, l.VatPercent,
                l.VatPoisha, l.TotalWithVatPoisha)));
        Assert.Equal(
            (96_000L, 10, 9_600L, 15, false, 15_840L, -40L, 121_400L),
            (bill.SubtotalPoisha, bill.ServiceChargePercent, bill.ServiceChargePoisha, bill.VatPercent,
                bill.PricesIncludeVat, bill.VatPoisha, bill.RoundingPoisha, bill.TotalPoisha));
        Assert.Equal(
            [("Cash", 50_000L), ("Card", 71_400L)],
            bill.Payments.Select(p => (p.Method, p.AmountPoisha)));
        Assert.DoesNotContain(
            "Rina",
            await (await rafi.PaidBillResponse(star.TableKey)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_paid_Bill_never_calls_itself_by_the_official_form_name()
    {
        var (star, asha, cashier, tableId) = await ATableThatOrdered();
        await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        var body = await (await asha.PaidBillResponse(star.TableKey)).Content.ReadAsStringAsync();

        Assert.DoesNotContain("mushak", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("6.3", body);
    }

    [Fact]
    public async Task Where_prices_include_VAT_each_line_shows_its_price_before_VAT()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        await app.BillSettings(star, vatPercent: 5, pricesIncludeVat: true, serviceChargePercent: 0);
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 2)))
            .EnsureSuccessStatusCode();
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
        await cashier.RecordPayment(await cashier.TableId(star), new PaymentRequest("Cash", 84_000)).Recorded();

        var line = Assert.Single((await asha.PaidBill(star.TableKey)).Lines);

        // 420 × 100/105 = 400; of the line's 840, 5/105 is VAT: 40.
        Assert.Equal((42_000L, 40_000L, 4_000L, 84_000L), (line.UnitPricePoisha, line.UnitPriceBeforeVatPoisha, line.VatPoisha, line.TotalWithVatPoisha));
    }

    [Fact]
    public async Task A_new_scan_with_the_new_code_starts_a_fresh_Order()
    {
        var (star, asha, cashier, tableId) = await ATableThatOrdered();
        await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        (await asha.EnterTableCode(star.TableKey, await app.TableCode(star), "Asha")).EnsureSuccessStatusCode();

        Assert.Empty((await asha.TableOrder(star.TableKey)).Rounds);
        Assert.Empty((await asha.Bill(star.TableKey)).Lines);
        Assert.Equal(HttpStatusCode.NotFound, (await asha.PaidBillResponse(star.TableKey)).StatusCode);
        Assert.Empty((await cashier.TableOrder(tableId)).Rounds);
        Assert.Empty(await (await app.SignedInStaff(star, StaffRole.Kitchen)).KitchenRounds());
    }

    [Fact]
    public async Task A_phone_sees_no_paid_Bill_while_its_Order_is_open_or_of_a_visit_it_never_joined()
    {
        var (star, asha, cashier, tableId) = await ATableThatOrdered();
        var stranger = app.NewGuestPhone();

        Assert.Equal(HttpStatusCode.NotFound, (await asha.PaidBillResponse(star.TableKey)).StatusCode);

        await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PaidBillResponse(star.TableKey)).StatusCode);
    }

    [Fact]
    public async Task The_Table_stops_asking_for_the_Bill_once_it_is_paid()
    {
        var (star, asha, cashier, tableId) = await ATableThatOrdered();
        (await asha.AskForTheBill(star.TableKey)).EnsureSuccessStatusCode();
        await using var screen = await cashier.OpenBillRequestsScreen(app);

        await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

        Assert.Equal("staff.bill-requests", await screen.NextHint());
        Assert.Empty(await cashier.BillRequests());
    }

    [Fact]
    public async Task A_Round_sent_while_the_Bill_is_paid_is_never_lost_on_the_closed_Order()
    {
        for (var run = 0; run < 5; run++)
        {
            var (star, _, cashier, tableId) = await ATableThatOrdered();
            var waiter = await app.SignedInStaff(star, StaffRole.Waiter);

            var paying = cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();
            var sending = waiter.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));
            await Task.WhenAll(paying, sending);

            // Either the Bill was paid first and the Round opened the next Order, or the Round landed first and the
            // Payment only covered part of the Bill: either way Tk 420 is still owed on the Order now open.
            var open = await cashier.StaffBill(tableId);
            Assert.Equal(42_000L, open.OwedPoisha);
            Assert.Equal((await paying).Paid ? 0 : 1, open.Payments.Count);
        }
    }

    private async Task<(SeededRestaurant Star, GuestPhone Asha, StaffDevice Cashier, Guid TableId)> ATableThatOrdered()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(star.TableKey, Guid.NewGuid(), new LineRequest(star.Items["Kacchi Biryani"], 1)))
            .EnsureSuccessStatusCode();
        var cashier = await app.SignedInStaff(star, StaffRole.Cashier);

        return (star, asha, cashier, await cashier.TableId(star));
    }
}
