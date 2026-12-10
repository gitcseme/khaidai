using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Billing;

/// <summary>A Discount on a whole Bill: a percentage of its subtotal, or a fixed amount; never both.</summary>
public sealed record BillDiscount(int? Percent, long? AmountPoisha, string Reason)
{
    /// <summary>The Order's Discount; null when it has none.</summary>
    public static BillDiscount? Of(Order order) =>
        order.DiscountReason is { } reason
            ? new BillDiscount(order.DiscountPercent, order.DiscountAmountPoisha, reason)
            : null;

    /// <summary>
    /// What it takes off <paramref name="subtotalPoisha"/>: never more than the subtotal, should items be Voided since.
    /// </summary>
    public long Of(long subtotalPoisha) =>
        Percent is { } percent
            ? Bill.HalfUp(subtotalPoisha * (decimal)percent / 100)
            : Math.Min(AmountPoisha ?? 0, subtotalPoisha);
}

/// <summary>
/// A Bill changed at the counter; <paramref name="OpenVisit"/> is the visit whose phones see it, while its Order is
/// still open at a Table.
/// </summary>
public sealed record BillChanged(TableVisit? OpenVisit);

/// <summary>
/// A Manager makes things right on a Bill: a Discount on the whole of it, or reopening it once paid to correct a
/// mistake. Each is recorded against them, with its reason. The unit of work is scoped to the Restaurant already.
/// </summary>
public sealed class BillCorrections(KhaidaiDb db, TimeProvider clock)
{
    public const int MaxReasonLength = 200;

    private static readonly Refusal OneKind =
        Refusal.Invalid("A Discount is a percentage or a fixed amount: give one of them.");

    private static readonly Refusal BadPercent =
        Refusal.Invalid("A Discount is 1% to 99%. For a free meal, Clear the Table.");

    private static readonly Refusal NoAmount = Refusal.Invalid("A fixed Discount needs an amount.");

    private static readonly Refusal OverSubtotal = Refusal.Invalid("A Discount can't be more than the subtotal.");

    private static readonly Refusal NothingLeftToPay =
        Refusal.Conflict("With this Discount nothing would be left to pay. For a free meal, Clear the Table.");

    private static readonly Refusal NoReason = Refusal.Invalid("Give a reason.");

    private static readonly Refusal LongReason = Refusal.Invalid($"A reason has at most {MaxReasonLength} characters.");

    /// <summary>
    /// Applies a Discount to the Order's whole Bill, replacing any it had, while the Bill can still change; never
    /// one that leaves nothing to pay, which only Clear Table settles.
    /// </summary>
    public async Task<Outcome<BillChanged>> Discount(Guid orderId, BillDiscount discount, StaffHand by)
    {
        if (WhyNot(discount.Reason) is { } badReason)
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

        var restaurant = await db.Restaurants.AsNoTracking().SingleAsync(r => r.Id == db.RestaurantId);
        var rounds = await db.BilledRounds(order.Id);
        var clean = discount with { Reason = discount.Reason.Trim() };
        var bill = Bill.Of(rounds, BillQueries.RulesOf(order, restaurant), clean);
        if (clean.AmountPoisha > bill.SubtotalPoisha)
        {
            return OverSubtotal;
        }

        if (bill.TotalPoisha <= (await db.PaymentsOf(order.Id)).Sum(p => p.AmountPoisha))
        {
            return NothingLeftToPay;
        }

        order.DiscountPercent = clean.Percent;
        order.DiscountAmountPoisha = clean.AmountPoisha;
        order.DiscountReason = clean.Reason;
        order.DiscountedByStaffId = by.StaffMemberId;
        order.DiscountedByName = by.Name;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new BillChanged(OpenVisitOf(order));
    }

    /// <summary>
    /// Reopens a paid Bill, for a reason, to correct a mistake: it keeps its number and the rules it was paid with,
    /// its Payments are set aside, and it is settled again at the counter. The Table it was paid at stays free.
    /// </summary>
    public async Task<Outcome<BillChanged>> Reopen(Guid orderId, string? reason, StaffHand by)
    {
        if (WhyNot(reason) is { } badReason)
        {
            return badReason;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Orders.LockSingleOrDefault(o => o.Id, orderId) is not { } order)
        {
            return Refusal.NotFound();
        }

        if (order.PaidAt is null)
        {
            return Refusal.Conflict(order.IsReopened
                ? $"Bill No. {order.BillNumber} is reopened already."
                : "Only a paid Bill can be reopened.");
        }

        var now = clock.GetUtcNow();
        order.PaidAt = null;
        order.ReopenedAt = now;
        order.ReopenReason = reason!.Trim();
        order.ReopenedByStaffId = by.StaffMemberId;
        order.ReopenedByName = by.Name;
        await db.Payments
            .Where(p => p.OrderId == order.Id && p.SetAsideAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SetAsideAt, now));

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new BillChanged(OpenVisit: null);
    }

    /// <summary>Why a reason won't do; null when it will.</summary>
    internal static Refusal? WhyNot(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? NoReason
        : reason.Trim().Length > MaxReasonLength ? LongReason
        : null;

    private static TableVisit? OpenVisitOf(Order order) =>
        order.ClosedAt is null ? new TableVisit(order.VisitId) : null;
}
