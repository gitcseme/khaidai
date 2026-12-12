using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>A Discount on a whole Bill: a percentage of its subtotal, or a fixed amount; never both.</summary>
public sealed record BillDiscount(int? Percent, long? AmountPoisha, string Reason)
{
    /// <summary>
    /// What it takes off <paramref name="subtotalPoisha"/>: never more than the subtotal, should items be Voided since.
    /// </summary>
    public long Of(long subtotalPoisha) =>
        Percent is { } percent
            ? Bill.HalfUp(subtotalPoisha * (decimal)percent / 100)
            : Math.Min(AmountPoisha ?? 0, subtotalPoisha);
}

/// <summary>
/// A Manager corrected a Bill at the counter; <paramref name="OpenVisit"/> is the visit whose phones see it, while
/// its Order is still open at a Table.
/// </summary>
public sealed record BillCorrected(Guid RestaurantId, TableVisit? OpenVisit) : Happening;

/// <summary>
/// A Manager makes things right on a Bill: a Discount on the whole of it, or reopening it once paid to correct a
/// mistake. Each is recorded against them, with its reason. The unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class BillCorrections(KhaidaiDb db, IHappenings happenings, TimeProvider clock)
{
    private static readonly Refusal OneKind =
        Refusal.Invalid("A Discount is a percentage or a fixed amount: give one of them.");

    private static readonly Refusal BadPercent =
        Refusal.Invalid("A Discount is 1% to 99%. For a free meal, Clear the Table.");

    private static readonly Refusal NoAmount = Refusal.Invalid("A fixed Discount needs an amount.");

    private static readonly Refusal OverSubtotal = Refusal.Invalid("A Discount can't be more than the subtotal.");

    private static readonly Refusal NothingLeftToPay =
        Refusal.Conflict("With this Discount nothing would be left to pay. For a free meal, Clear the Table.");

    /// <summary>
    /// Applies a Discount to the Order's whole Bill, replacing any it had, while the Bill can still change; never
    /// one that leaves nothing to pay, which only Clear Table settles.
    /// </summary>
    public async Task<Outcome<Saved>> Discount(Guid orderId, BillDiscount discount, StaffHand by)
    {
        if (Order.WhyNotReason(discount.Reason) is { } badReason)
        {
            return badReason;
        }

        if ((discount.Percent is null) == (discount.AmountPoisha is null))
        {
            return OneKind;
        }

        if (discount.Percent is < 1 or > 99)
        {
            return BadPercent;
        }

        if (discount.AmountPoisha is <= 0)
        {
            return NoAmount;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.LockUnpaidOrder(orderId) is not { } order)
        {
            return Refusal.NotFound();
        }

        var clean = discount with { Reason = discount.Reason.Trim() };
        var discounted = (await db.BillOf(order)).With(clean);
        if (clean.AmountPoisha > discounted.Bill.SubtotalPoisha)
        {
            return OverSubtotal;
        }

        if (discounted.OwedPoisha <= 0)
        {
            return NothingLeftToPay;
        }

        order.Discount(clean.Percent, clean.AmountPoisha, clean.Reason, by);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return await Corrected(OpenVisitOf(order));
    }

    /// <summary>
    /// Reopens a paid Bill, for a reason, to correct a mistake: it keeps its number and the rules it was paid with,
    /// its Payments are set aside, and it is settled again at the counter. The Table it was paid at stays free.
    /// </summary>
    public async Task<Outcome<Saved>> Reopen(Guid orderId, string? reason, StaffHand by)
    {
        if (Order.WhyNotReason(reason) is { } badReason)
        {
            return badReason;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Orders.LockSingleOrDefault(o => o.Id, orderId) is not { } order)
        {
            return Refusal.NotFound();
        }

        var now = clock.GetUtcNow();
        if (order.Reopen(reason!, by, now) is { } refusal)
        {
            return refusal;
        }

        await db.Payments
            .Where(p => p.OrderId == order.Id)
            .ThatCount()
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SetAsideAt, now));

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return await Corrected(openVisit: null);
    }

    private async Task<Outcome<Saved>> Corrected(TableVisit? openVisit)
    {
        await happenings.Tell(new BillCorrected(db.RestaurantId, openVisit));

        return Saved.Now;
    }

    private static TableVisit? OpenVisitOf(Order order) =>
        order.Status == OrderStatus.Open ? new TableVisit(order.VisitId) : null;
}
