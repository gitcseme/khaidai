using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A Manager applies a Discount to the whole Bill, a percentage or a fixed amount, with a reason and the PIN again.
/// It comes off the subtotal before the service charge and VAT, and every phone at the Table sees it; only Staff see
/// its reason.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class DiscountTests(KhaidaiApp app)
{
    [Fact]
    public async Task A_percentage_Discount_comes_off_before_the_service_charge_and_VAT()
    {
        var (star, asha, manager, tableId) = await ATableThatOrderedTk960(15, pricesIncludeVat: false, 10);
        await using var screen = await asha.OpenTableScreen(app, star.TableKey);

        var applied = await (await manager.SteppedUp())
            .ApplyDiscount(await manager.OpenOrderId(tableId), new DiscountRequest(10, null, "Long wait"));

        Assert.Equal(HttpStatusCode.NoContent, applied.StatusCode);
        Assert.Equal("table.order", await screen.NextHint());

        // 960 − 96 = 864; service charge 86.40; VAT 15% of 950.40 = 142.56; 1,092.96 rounded down to 1,092.
        var bill = await asha.Bill(star.TableKey);
        Assert.Equal(
            (96_000L, 9_600L, 8_640L, 14_256L, -96L, 109_200L),
            (bill.SubtotalPoisha, bill.DiscountPoisha, bill.ServiceChargePoisha, bill.VatPoisha, bill.RoundingPoisha,
                bill.TotalPoisha));
        var atCounter = await manager.StaffBill(tableId);
        Assert.Equal((109_200L, "Long wait"), (atCounter.OwedPoisha, atCounter.DiscountReason));
    }

    [Fact]
    public async Task A_fixed_Discount_comes_off_as_it_is_and_VAT_included_is_extracted_after_it()
    {
        var (star, asha, manager, tableId) = await ATableThatOrderedTk960(5, pricesIncludeVat: true, 0);

        (await (await manager.SteppedUp())
                .ApplyDiscount(await manager.OpenOrderId(tableId), new DiscountRequest(null, 10_000, "Regular")))
            .EnsureSuccessStatusCode();

        // 960 − 100 = 860, VAT included: 860 × 5/105 = 40.95.
        var bill = await asha.Bill(star.TableKey);
        Assert.Equal(
            (10_000L, 0L, 4_095L, 0L, 86_000L),
            (bill.DiscountPoisha, bill.ServiceChargePoisha, bill.VatPoisha, bill.RoundingPoisha, bill.TotalPoisha));
    }

    [Fact]
    public async Task A_new_Discount_replaces_the_last_one_and_the_paid_Bill_keeps_it()
    {
        var (star, asha, manager, tableId) = await ATableThatOrderedTk960(0, pricesIncludeVat: false, 0);
        var orderId = await manager.OpenOrderId(tableId);
        await manager.SteppedUp();

        (await manager.ApplyDiscount(orderId, new DiscountRequest(50, null, "Wrong"))).EnsureSuccessStatusCode();
        (await manager.ApplyDiscount(orderId, new DiscountRequest(null, 6_000, "Birthday"))).EnsureSuccessStatusCode();
        await manager.RecordPayment(tableId, new PaymentRequest("Cash", 90_000)).Recorded();

        var paid = await asha.PaidBill(star.TableKey);
        Assert.Equal((96_000L, 6_000L, 90_000L), (paid.SubtotalPoisha, paid.DiscountPoisha, paid.TotalPoisha));
    }

    [Fact]
    public async Task The_phones_see_the_Discount_but_never_its_reason()
    {
        var (star, asha, manager, tableId) = await ATableThatOrderedTk960(0, pricesIncludeVat: false, 0);
        (await (await manager.SteppedUp())
                .ApplyDiscount(await manager.OpenOrderId(tableId), new DiscountRequest(null, 6_000, "Owner's friend")))
            .EnsureSuccessStatusCode();

        Assert.DoesNotContain("friend", await (await asha.BillResponse(star.TableKey)).Content.ReadAsStringAsync());

        await manager.RecordPayment(tableId, new PaymentRequest("Cash", 90_000)).Recorded();
        Assert.DoesNotContain("friend", await (await asha.PaidBillResponse(star.TableKey)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_Discount_needs_the_PIN_again()
    {
        var (_, _, manager, tableId) = await ATableThatOrderedTk960(0, false, 0);

        var refused = await manager.ApplyDiscount(
            await manager.OpenOrderId(tableId),
            new DiscountRequest(10, null, "Long wait"));

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Theory]
    [InlineData(StaffRole.Cashier)]
    [InlineData(StaffRole.Waiter)]
    [InlineData(StaffRole.Kitchen)]
    public async Task Only_Managers_and_Owners_Discount(StaffRole role)
    {
        var (star, _, manager, tableId) = await ATableThatOrderedTk960(0, false, 0);
        var orderId = await manager.OpenOrderId(tableId);
        var other = await (await app.SignedInStaff(star, role)).SteppedUp();

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await other.ApplyDiscount(orderId, new DiscountRequest(10, null, "Long wait"))).StatusCode);
    }

    [Theory]
    [InlineData(0, null, "Long wait")]
    [InlineData(100, null, "Long wait")]
    [InlineData(null, 0L, "Long wait")]
    [InlineData(null, 96_100L, "Long wait")]
    [InlineData(10, 1_000L, "Long wait")]
    [InlineData(null, null, "Long wait")]
    [InlineData(10, null, " ")]
    public async Task A_Discount_is_a_percentage_or_an_amount_up_to_the_subtotal_with_a_reason(
        int? percent,
        long? amountPoisha,
        string reason)
    {
        var (_, _, manager, tableId) = await ATableThatOrderedTk960(0, false, 0);

        var refused = await (await manager.SteppedUp())
            .ApplyDiscount(await manager.OpenOrderId(tableId), new DiscountRequest(percent, amountPoisha, reason));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.NotNull(await refused.ProblemDetail());
    }

    [Fact]
    public async Task A_Discount_always_leaves_something_to_pay()
    {
        var (_, _, manager, tableId) = await ATableThatOrderedTk960(0, false, 0);
        var orderId = await manager.OpenOrderId(tableId);
        await manager.SteppedUp();

        // The whole subtotal off leaves nothing to pay: a free meal is a Cleared Table.
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await manager.ApplyDiscount(orderId, new DiscountRequest(null, 96_000, "Free meal"))).StatusCode);

        // Nor below, or up to, what was paid already.
        await manager.RecordPayment(tableId, new PaymentRequest("Cash", 86_400)).Recorded();
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await manager.ApplyDiscount(orderId, new DiscountRequest(10, null, "Long wait"))).StatusCode);
    }

    /// <summary>2 × Kacchi Biryani at Tk 420 and a Borhani at Tk 120: Tk 960, with a Manager at the counter.</summary>
    private async Task<(SeededRestaurant Star, GuestPhone Asha, StaffDevice Manager, Guid TableId)>
        ATableThatOrderedTk960(int vatPercent, bool pricesIncludeVat, int serviceChargePercent)
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000), ("Borhani", 12_000));
        await app.BillSettings(star, vatPercent, pricesIncludeVat, serviceChargePercent);
        var asha = await app.SeatedGuestPhone(star, "Asha");
        (await asha.SendRound(
                star.TableKey,
                Guid.NewGuid(),
                new LineRequest(star.Items["Kacchi Biryani"], 2),
                new LineRequest(star.Items["Borhani"], 1)))
            .EnsureSuccessStatusCode();
        var manager = await app.SignedInStaff(star, StaffRole.Manager);

        return (star, asha, manager, await manager.TableId(star));
    }
}
