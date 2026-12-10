using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Every phone at the Table sees an exact Bill, in integer poisha: the subtotal of the items not Voided, the service
/// charge as its own line, VAT on the subtotal plus service charge (added, or extracted when prices include it), and
/// a rounding line that takes the total down to whole taka. Fractions of a poisha round half up.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class BillTests(KhaidaiApp app)
{
    [Fact]
    public async Task VAT_is_added_on_the_subtotal_and_service_charge_and_the_total_is_rounded_down_to_whole_taka()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000), ("Borhani", 12_000));
        await app.BillSettings(star, vatPercent: 15, pricesIncludeVat: false, serviceChargePercent: 10);
        var asha = await app.SeatedGuestPhone(star, "Asha");
        await Sent(
            asha,
            star,
            new LineRequest(star.Items["Kacchi Biryani"], 2),
            new LineRequest(star.Items["Borhani"], 1));

        var bill = await asha.Bill(star.TableKey);

        Assert.Equal(
            [("Kacchi Biryani", 2, 35_000L, 70_000L), ("Borhani", 1, 12_000L, 12_000L)],
            bill.Lines.Select(l => (l.Name.En!, l.Quantity, l.UnitPricePoisha, l.TotalPoisha)));
        Assert.Equal(
            (82_000L, 10, 8_200L, 15, false, 13_530L, -30L, 103_700L),
            (bill.SubtotalPoisha, bill.ServiceChargePercent, bill.ServiceChargePoisha, bill.VatPercent,
                bill.PricesIncludeVat, bill.VatPoisha, bill.RoundingPoisha, bill.TotalPoisha));
    }

    [Fact]
    public async Task When_prices_include_VAT_it_is_extracted_from_the_subtotal_and_service_charge_not_added()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_500), ("Borhani", 12_000));
        await app.BillSettings(star, vatPercent: 15, pricesIncludeVat: true, serviceChargePercent: 10);
        var asha = await app.SeatedGuestPhone(star, "Asha");
        await Sent(
            asha,
            star,
            new LineRequest(star.Items["Kacchi Biryani"], 1),
            new LineRequest(star.Items["Borhani"], 1));

        var bill = await asha.Bill(star.TableKey);

        // 475 + 47.50 service charge = 522.50, of which 15/115 is VAT: 68.15217… → 68.15. Rounded down to 522.
        Assert.Equal(
            (47_500L, 4_750L, true, 6_815L, -50L, 52_200L),
            (bill.SubtotalPoisha, bill.ServiceChargePoisha, bill.PricesIncludeVat, bill.VatPoisha, bill.RoundingPoisha,
                bill.TotalPoisha));
    }

    [Fact]
    public async Task VAT_extracted_from_prices_rounds_to_the_nearest_poisha()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_500), ("Borhani", 12_000));
        await app.BillSettings(star, vatPercent: 5, pricesIncludeVat: true, serviceChargePercent: 0);
        var asha = await app.SeatedGuestPhone(star, "Asha");
        await Sent(
            asha,
            star,
            new LineRequest(star.Items["Kacchi Biryani"], 1),
            new LineRequest(star.Items["Borhani"], 1));

        var bill = await asha.Bill(star.TableKey);

        // 475 of which 5/105 is VAT: 22.619… → 22.62; the total stays 475, whole taka already.
        Assert.Equal(
            (47_500L, 0L, 2_262L, 0L, 47_500L),
            (bill.SubtotalPoisha, bill.ServiceChargePoisha, bill.VatPoisha, bill.RoundingPoisha, bill.TotalPoisha));
    }

    [Fact]
    public async Task VAT_rounds_half_up_to_the_poisha_before_the_total_is_rounded_down()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_500), ("Borhani", 12_000));
        await app.BillSettings(star, vatPercent: 5, pricesIncludeVat: false, serviceChargePercent: 10);
        var asha = await app.SeatedGuestPhone(star, "Asha");
        await Sent(
            asha,
            star,
            new LineRequest(star.Items["Kacchi Biryani"], 1),
            new LineRequest(star.Items["Borhani"], 1));

        var bill = await asha.Bill(star.TableKey);

        // 522.50 × 5% = 26.125 → 26.13; 548.63 rounded down to 548.
        Assert.Equal(
            (47_500L, 4_750L, 2_613L, -63L, 54_800L),
            (bill.SubtotalPoisha, bill.ServiceChargePoisha, bill.VatPoisha, bill.RoundingPoisha, bill.TotalPoisha));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_no_VAT_and_no_service_charge_the_total_is_the_subtotal(bool pricesIncludeVat)
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000), ("Borhani", 12_000));
        await app.BillSettings(star, vatPercent: 0, pricesIncludeVat, serviceChargePercent: 0);
        var asha = await app.SeatedGuestPhone(star, "Asha");
        await Sent(
            asha,
            star,
            new LineRequest(star.Items["Kacchi Biryani"], 2),
            new LineRequest(star.Items["Borhani"], 1));

        var bill = await asha.Bill(star.TableKey);

        Assert.Equal(
            (82_000L, 0, 0L, 0, 0L, 0L, 82_000L),
            (bill.SubtotalPoisha, bill.ServiceChargePercent, bill.ServiceChargePoisha, bill.VatPercent, bill.VatPoisha,
                bill.RoundingPoisha, bill.TotalPoisha));
    }

    [Fact]
    public async Task Every_Round_from_every_phone_counts_but_Voided_items_and_Rounds_dont()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000), ("Borhani", 12_000), ("Firni", 8_000));
        await app.BillSettings(star, vatPercent: 15, pricesIncludeVat: false, serviceChargePercent: 0);
        var asha = await app.SeatedGuestPhone(star, "Asha");
        var rafi = await app.SeatedGuestPhone(star, "Rafi");
        var ashas = Guid.NewGuid();
        (await asha.SendRound(
                star.TableKey,
                ashas,
                new LineRequest(star.Items["Kacchi Biryani"], 1),
                new LineRequest(star.Items["Borhani"], 2)))
            .EnsureSuccessStatusCode();
        var rafis = Guid.NewGuid();
        (await rafi.SendRound(star.TableKey, rafis, new LineRequest(star.Items["Firni"], 1))).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromSeconds(30)); // a phone sends at most 1 Round every 30 seconds
        await Sent(rafi, star, new LineRequest(star.Items["Kacchi Biryani"], 1));

        var kitchen = await app.SignedInStaff(star, StaffRole.Kitchen);
        (await kitchen.StepUp(KhaidaiApp.StaffPin)).EnsureSuccessStatusCode();
        var borhani = (await kitchen.KitchenRounds()).Single(r => r.Id == ashas).Lines.Single(l => l.Name == "Borhani");
        (await kitchen.VoidItem(ashas, borhani.Id, "GuestChangedMind")).EnsureSuccessStatusCode();
        (await kitchen.VoidRound(rafis, "MistakenOrPrank")).EnsureSuccessStatusCode();

        foreach (var phone in new[] { asha, rafi })
        {
            var bill = await phone.Bill(star.TableKey);

            Assert.Equal(["Kacchi Biryani", "Kacchi Biryani"], bill.Lines.Select(l => l.Name.En));
            Assert.Equal((70_000L, 10_500L, 80_500L), (bill.SubtotalPoisha, bill.VatPoisha, bill.TotalPoisha));
        }
    }

    [Fact]
    public async Task A_price_change_on_the_Menu_never_changes_the_Bill_of_a_Round_already_sent()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000));
        var asha = await app.SeatedGuestPhone(star, "Asha");
        await Sent(asha, star, new LineRequest(star.Items["Kacchi Biryani"], 1));

        await app.Arrange.MenuPrice(star, "Kacchi Biryani", 40_000);

        Assert.Equal(35_000L, (await asha.Bill(star.TableKey)).TotalPoisha);
    }

    [Fact]
    public async Task Before_the_first_Round_the_Bill_is_empty()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000));
        await app.BillSettings(star, vatPercent: 15, pricesIncludeVat: false, serviceChargePercent: 10);
        var asha = await app.SeatedGuestPhone(star, "Asha");

        var bill = await asha.Bill(star.TableKey);

        Assert.Empty(bill.Lines);
        Assert.Equal(
            (0L, 0L, 0L, 0L, false),
            (bill.SubtotalPoisha, bill.VatPoisha, bill.TotalPoisha, bill.RoundingPoisha, bill.BillRequested));
    }

    [Fact]
    public async Task Only_phones_that_entered_the_Table_Code_see_the_Bill()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 35_000));
        await Sent(await app.SeatedGuestPhone(star, "Asha"), star, new LineRequest(star.Items["Kacchi Biryani"], 1));

        Assert.Equal(HttpStatusCode.Forbidden, (await app.NewGuestPhone().BillResponse(star.TableKey)).StatusCode);
    }

    private static async Task Sent(GuestPhone phone, SeededRestaurant restaurant, params LineRequest[] lines) =>
        (await phone.SendRound(restaurant.TableKey, Guid.NewGuid(), lines)).EnsureSuccessStatusCode();
}
