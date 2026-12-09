using System.Net;
using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// A paid Bill gets the next number of its Restaurant's gapless serial, taken inside the paying transaction, however
/// many Bills are paid at once; each Restaurant counts its own.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class BillNumberTests(KhaidaiApp app)
{
    [Fact]
    public async Task Bills_paid_at_the_same_moment_at_different_Tables_get_numbers_with_no_gaps()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var owner = await app.SignedInStaff(star, StaffRole.Owner);
        var tableIds = new List<Guid> { await owner.TableId(star) };
        for (var label = 1; label <= 7; label++)
        {
            tableIds.Add((await owner.AddedTable($"Patio {label}")).Id);
        }

        foreach (var tableId in tableIds)
        {
            await owner.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));
        }

        var cashiers = await Task.WhenAll(tableIds.Select(_ => app.SignedInStaff(star, StaffRole.Cashier)));
        var results = await Task.WhenAll(tableIds.Select((tableId, i) =>
            cashiers[i].RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded()));

        Assert.Equal(Enumerable.Range(1, 8), results.Select(r => r.BillNumber!.Value).Order());
    }

    [Fact]
    public async Task Two_Cashiers_settling_one_Bill_at_once_pay_it_once()
    {
        var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
        var first = await app.SignedInStaff(star, StaffRole.Cashier);
        var second = await app.SignedInStaff(star, StaffRole.Manager);
        var tableId = await first.TableId(star);
        await first.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));

        var responses = await Task.WhenAll(
            first.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)),
            second.RecordPayment(tableId, new PaymentRequest("Card", 42_000)));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict],
            responses.Select(r => r.StatusCode).Order());

        // The next Bill takes the next number: the refused Payment used none.
        await first.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));
        var next = await first.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();
        Assert.Equal(2, next.BillNumber);
    }

    [Fact]
    public async Task Each_Restaurant_numbers_its_own_Bills_from_1()
    {
        foreach (var _ in Enumerable.Range(0, 2))
        {
            var star = await app.Arrange.Restaurant(("Kacchi Biryani", 42_000));
            var cashier = await app.SignedInStaff(star, StaffRole.Cashier);
            var tableId = await cashier.TableId(star);
            await cashier.Ordered(tableId, new LineRequest(star.Items["Kacchi Biryani"], 1));

            var paid = await cashier.RecordPayment(tableId, new PaymentRequest("Cash", 42_000)).Recorded();

            Assert.Equal(1, paid.BillNumber);
        }
    }
}
