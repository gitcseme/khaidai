using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Billing;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>
/// The Bill: how a Manager has it worked out, the Bill every phone at the Table sees, "Ask for the Bill", which
/// lights the Table up for Waiters, Cashiers and Managers, and the Payments that settle it at the counter.
/// </summary>
public static class BillEndpoints
{
    /// <param name="VatPercent">0 (none), 5 or 15.</param>
    /// <param name="PricesIncludeVat">Menu prices include VAT: the Bill extracts it instead of adding it.</param>
    /// <param name="ServiceChargePercent">0 to 20, of the subtotal.</param>
    /// <param name="Bin">The Restaurant's VAT Business Identification Number, on its paid Bills; null until set.</param>
    public sealed record BillSettingsDto(
        int VatPercent,
        bool PricesIncludeVat,
        int ServiceChargePercent,
        string? Bin = null);

    /// <summary>
    /// The Bill of the Table's open Order, in poisha: <paramref name="RoundingPoisha"/> takes the total down to whole
    /// taka, so it is 0 or below; <paramref name="BillRequested"/> once a phone there has asked for it.
    /// </summary>
    public sealed record BillDto(
        IReadOnlyList<BillLineDto> Lines,
        long SubtotalPoisha,
        int ServiceChargePercent,
        long ServiceChargePoisha,
        int VatPercent,
        bool PricesIncludeVat,
        long VatPoisha,
        long RoundingPoisha,
        long TotalPoisha,
        bool BillRequested,
        long DiscountPoisha);

    /// <param name="Options">The picked Options' names, as they were when the Round arrived.</param>
    public sealed record BillLineDto(
        Bilingual Name,
        IReadOnlyList<Bilingual> Options,
        int Quantity,
        long UnitPricePoisha,
        long TotalPoisha);

    /// <summary>A Table whose Guests asked for the Bill, lit up for Waiters, Cashiers and Managers.</summary>
    public sealed record BillRequestDto(Guid TableId, string Table, DateTimeOffset BillRequestedAt);

    /// <param name="Method">"Cash" or "Card".</param>
    /// <param name="BuyerName">With <paramref name="BuyerBin"/>, required to settle a Bill over Tk 25,000.</param>
    public sealed record PaymentRequest(
        string Method,
        long AmountPoisha,
        string? VatChallanNumber,
        string? BuyerName,
        string? BuyerBin);

    /// <param name="By">The Staff member who took it, by name as it was then.</param>
    public sealed record PaymentDto(string Method, long AmountPoisha, DateTimeOffset PaidAt, string By);

    /// <summary>A Payment as the phones see it on the paid Bill: no Staff name reaches the Guests.</summary>
    public sealed record PaidPaymentDto(string Method, long AmountPoisha, DateTimeOffset PaidAt);

    /// <param name="BuyerRequired">The Bill is over Tk 25,000: the buyer's name and BIN are required to settle it.</param>
    public sealed record StaffBillDto(
        BillDto Bill,
        IReadOnlyList<PaymentDto> Payments,
        long PaidPoisha,
        long OwedPoisha,
        bool BuyerRequired,
        string? DiscountReason);

    /// <param name="Paid">This Payment settled the Bill: it has its number, and the Table its new Table Code.</param>
    public sealed record PaymentResultDto(bool Paid, long OwedPoisha, int? BillNumber, string? NewTableCode);

    /// <summary>
    /// A paid Bill, laid out field by field as the official VAT form is (Restaurant and BIN, Bill number, date
    /// and time, buyer, per line the unit price before VAT, VAT rate and amount and total with VAT, grand total),
    /// but never named after it.
    /// </summary>
    public sealed record PaidBillDto(
        int Number,
        DateTimeOffset PaidAt,
        Bilingual Restaurant,
        string? RestaurantBin,
        string? VatChallanNumber,
        string? BuyerName,
        string? BuyerBin,
        IReadOnlyList<PaidBillLineDto> Lines,
        long SubtotalPoisha,
        int ServiceChargePercent,
        long ServiceChargePoisha,
        int VatPercent,
        bool PricesIncludeVat,
        long VatPoisha,
        long RoundingPoisha,
        long TotalPoisha,
        IReadOnlyList<PaidPaymentDto> Payments,
        long DiscountPoisha);

    /// <summary>
    /// The Orders of the calendar days <paramref name="From"/> to <paramref name="To"/>, Bangladesh time:
    /// <paramref name="Count"/> paid Orders, whose totals sum to <paramref name="TotalPoisha"/>. Orders in progress,
    /// Cleared or reopened are listed too, but count toward neither.
    /// </summary>
    public sealed record OrdersListDto(
        DateOnly From,
        DateOnly To,
        int Count,
        long TotalPoisha,
        IReadOnlyList<OrderRowDto> Orders);

    /// <param name="Status">"Paid", "InProgress", "Cleared" or "Reopened".</param>
    /// <param name="CompletedAt">When its Bill was paid or the Table Cleared; null while in progress.</param>
    /// <param name="PaymentMethods">"Cash" and "Card", each once, in the order they were first taken.</param>
    public sealed record OrderRowDto(
        Guid OrderId,
        string Status,
        DateTimeOffset? CompletedAt,
        string Table,
        int? BillNumber,
        long TotalPoisha,
        IReadOnlyList<string> PaymentMethods);

    /// <param name="UnitPricePoisha">The frozen Menu price, as the Guests saw it.</param>
    public sealed record PaidBillLineDto(
        Bilingual Name,
        IReadOnlyList<Bilingual> Options,
        int Quantity,
        long UnitPricePoisha,
        long UnitPriceBeforeVatPoisha,
        int VatPercent,
        long VatPoisha,
        long TotalWithVatPoisha);

    public static void MapBill(this IEndpointRouteBuilder app)
    {
        var table = app.MapTableGroup();

        table.MapGet("/bill", async (string tableKey, HttpContext http, TableBill bill) =>
            await bill.View(tableKey, http.DeviceToken()).Answer(view => Results.Ok(ToDto(view))));
        table.MapPost("/bill-request", AskForTheBill);

        // The phone keeps the paid Bill of its visit after the Order closed and its link to the Table ended.
        table.MapGet("/paid-bill", async (string tableKey, HttpContext http, TableBill bill) =>
            await bill.Paid(tableKey, http.DeviceToken()).Answer(paid => Results.Ok(ToDto(paid))));

        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var staff = app.MapStaffGroup("/api/staff");

        staff.MapGet("/settings/bill", async (BillingSettings settings) => ToDto(await settings.Get()))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        staff.MapPut("/settings/bill", async (BillSettingsDto request, BillingSettings settings) =>
                await settings.Change(
                        new BillSetup(
                            new BillRules(request.VatPercent, request.PricesIncludeVat, request.ServiceChargePercent),
                            request.Bin))
                    .Answer(r => Results.Ok(ToDto(r))))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        // The Orders list: Owners any range of days, Managers today (the rule is OrdersList's).
        staff.MapGet("/orders", async (DateOnly? from, DateOnly? to, ClaimsPrincipal user, OrdersList orders) =>
                await orders.Of(from, to, user.HeldStaffRoles()).Answer(list => Results.Ok(ToDto(list))))
            .RequirePermission(StaffPermission.OrdersList);

        staff.MapGet("/bill-requests", async (BillRequests requests) =>
                (await requests.Open()).Select(r => new BillRequestDto(r.TableId, r.Table, r.BillRequestedAt)))
            .RequirePermission(StaffPermission.WaiterCalls);

        var counter = app.MapStaffGroup("/api/staff/tables/{tableId:guid}")
            .RequirePermission(StaffPermission.PaymentsAndPhones);

        counter.MapGet("/bill", async (Guid tableId, BillPayments payments) =>
            await payments.View(tableId).Answer(bill => Results.Ok(ToDto(bill))));
        counter.MapPost("/payments", RecordPayment);

        // A Bill by its Order: the open one at a Table, or one a Manager reopened, which no Table holds any more.
        var orders = app.MapStaffGroup("/api/staff/orders/{orderId:guid}");

        orders.MapGet("/bill", async (Guid orderId, BillPayments payments) =>
                await payments.ViewOrder(orderId).Answer(bill => Results.Ok(ToDto(bill))))
            .RequirePermission(StaffPermission.PaymentsAndPhones);

        orders.MapPost("/payments", RecordOrderPayment).RequirePermission(StaffPermission.PaymentsAndPhones);

        // A Discount is a sensitive action: the PIN again, on this device, in the last couple of minutes.
        orders.MapPost("/discount", ApplyDiscount)
            .RequirePermission(StaffPermission.RunTheRestaurant)
            .RequireStepUp();

        orders.MapPost("/reopen", ReopenBill)
            .RequirePermission(StaffPermission.RunTheRestaurant)
            .RequireStepUp();
    }

    /// <param name="Reason">Why, in the Manager's words.</param>
    public sealed record ReopenRequest(string? Reason);

    private static async Task<IResult> ReopenBill(
        Guid orderId,
        ReopenRequest request,
        ClaimsPrincipal user,
        BillCorrections corrections,
        LiveHints hints)
    {
        var outcome = await corrections.Reopen(orderId, request.Reason, user.StaffHand());

        if (outcome is Outcome<BillChanged>.Done { Value: var changed })
        {
            await BillChanged(user, changed, hints);
        }

        return outcome.Answer(_ => Results.NoContent());
    }

    /// <param name="Percent">1 to 100, of the subtotal; or null, with <paramref name="AmountPoisha"/>.</param>
    public sealed record DiscountRequest(int? Percent, long? AmountPoisha, string? Reason);

    /// <summary>A Discount tells the Staff screens on Tables' Orders, and the phones while the Order is open.</summary>
    private static async Task<IResult> ApplyDiscount(
        Guid orderId,
        DiscountRequest request,
        ClaimsPrincipal user,
        BillCorrections corrections,
        LiveHints hints)
    {
        var outcome = await corrections.Discount(
            orderId,
            new BillDiscount(request.Percent, request.AmountPoisha, request.Reason ?? ""),
            user.StaffHand());

        if (outcome is Outcome<BillChanged>.Done { Value: var changed })
        {
            await BillChanged(user, changed, hints);
        }

        return outcome.Answer(_ => Results.NoContent());
    }

    private static async Task BillChanged(ClaimsPrincipal user, BillChanged changed, LiveHints hints)
    {
        await hints.PaymentsChanged(user.StaffRestaurantId());
        if (changed.OpenVisit is { } visit)
        {
            await hints.TableChanged(visit);
        }
    }

    /// <summary>
    /// A Payment toward a Bill by its Order: the open Order's, as at its Table, or a reopened Bill's.
    /// </summary>
    private static async Task<IResult> RecordOrderPayment(
        Guid orderId,
        PaymentRequest request,
        ClaimsPrincipal user,
        BillPayments payments,
        LiveHints hints)
    {
        var outcome = await payments.PayOrder(orderId, ToPayment(request), user.StaffHand());

        return await Recorded(outcome, hints);
    }

    private static PaymentToRecord ToPayment(PaymentRequest request) =>
        new(request.Method ?? "", request.AmountPoisha, request.VatChallanNumber, request.BuyerName, request.BuyerBin);

    /// <summary>A first request tells every phone at the Table and every Staff screen that lights Tables up.</summary>
    private static async Task<IResult> AskForTheBill(
        string tableKey,
        HttpContext http,
        BillRequests requests,
        LiveHints hints)
    {
        var outcome = await requests.Ask(tableKey, http.DeviceToken());

        if (outcome is Outcome<BillAsked>.Done { Value: { IsNew: true } asked })
        {
            await hints.TableChanged(asked.Visit);
            await hints.BillRequestsChanged(asked.RestaurantId);
        }

        return outcome.Answer(_ => Results.NoContent());
    }

    /// <summary>
    /// A Payment tells the other Staff screens on Tables' Orders; one that pays the Bill also tells the Kitchen, the
    /// screens that light Tables up, and every phone of the visit that just ended.
    /// </summary>
    private static async Task<IResult> RecordPayment(
        Guid tableId,
        PaymentRequest request,
        ClaimsPrincipal user,
        BillPayments payments,
        LiveHints hints)
    {
        var outcome = await payments.Pay(tableId, ToPayment(request), user.StaffHand());

        return await Recorded(outcome, hints);
    }

    private static async Task<IResult> Recorded(Outcome<PaymentRecorded> outcome, LiveHints hints)
    {
        if (outcome is Outcome<PaymentRecorded>.Done { Value: var recorded })
        {
            await (recorded.Paid
                ? hints.OrderClosed(recorded.RestaurantId, recorded.ClosedVisit)
                : hints.PaymentsChanged(recorded.RestaurantId));
        }

        return outcome.Answer(r => Results.Ok(new PaymentResultDto(r.Paid, r.OwedPoisha, r.BillNumber, r.NewTableCode)));
    }

    private static BillDto ToDto(TableBillView view) => ToDto(view.Bill, view.BillRequested);

    private static BillDto ToDto(Bill bill, bool billRequested) => new(
        bill.Lines
            .Select(l => new BillLineDto(l.Name, l.Options, l.Quantity, l.UnitPricePoisha, l.TotalPoisha))
            .ToList(),
        bill.SubtotalPoisha,
        bill.Rules.ServiceChargePercent,
        bill.ServiceChargePoisha,
        bill.Rules.VatPercent,
        bill.Rules.PricesIncludeVat,
        bill.VatPoisha,
        bill.RoundingPoisha,
        bill.TotalPoisha,
        billRequested,
        bill.DiscountPoisha);

    private static StaffBillDto ToDto(StaffBill bill) => new(
        ToDto(bill.Bill, bill.BillRequested),
        bill.Payments.Select(ToDto).ToList(),
        bill.PaidPoisha,
        bill.OwedPoisha,
        bill.BuyerRequired,
        bill.Bill.Discount?.Reason);

    private static PaidBillDto ToDto(PaidBillView paid)
    {
        var (order, restaurant, bill, payments) = paid;

        return new PaidBillDto(
            order.BillNumber!.Value,
            order.PaidAt!.Value,
            new Bilingual(restaurant.NameEn, restaurant.NameBn),
            order.PaidRestaurantBin,
            order.VatChallanNumber,
            order.BuyerName,
            order.BuyerBin,
            bill.Lines
                .Select(l => new PaidBillLineDto(
                    l.Name,
                    l.Options,
                    l.Quantity,
                    l.UnitPricePoisha,
                    l.UnitPriceBeforeVatPoisha,
                    bill.Rules.VatPercent,
                    l.VatPoisha,
                    l.TotalWithVatPoisha))
                .ToList(),
            bill.SubtotalPoisha,
            bill.Rules.ServiceChargePercent,
            bill.ServiceChargePoisha,
            bill.Rules.VatPercent,
            bill.Rules.PricesIncludeVat,
            bill.VatPoisha,
            bill.RoundingPoisha,
            bill.TotalPoisha,
            payments.Select(p => new PaidPaymentDto(p.Method.ToString(), p.AmountPoisha, p.PaidAt)).ToList(),
            bill.DiscountPoisha);
    }

    private static OrdersListDto ToDto(OrdersOfDays list) => new(
        list.From,
        list.To,
        list.Count,
        list.TotalPoisha,
        list.Orders
            .Select(o => new OrderRowDto(
                o.OrderId,
                o.Status.ToString(),
                o.CompletedAt,
                o.Table,
                o.BillNumber,
                o.TotalPoisha,
                o.PaymentMethods.Select(m => m.ToString()).ToList()))
            .ToList());

    private static PaymentDto ToDto(Payment payment) =>
        new(payment.Method.ToString(), payment.AmountPoisha, payment.PaidAt, payment.StaffName);

    private static BillSettingsDto ToDto(BillSetup setup) =>
        new(setup.Rules.VatPercent, setup.Rules.PricesIncludeVat, setup.Rules.ServiceChargePercent, setup.Bin);
}
