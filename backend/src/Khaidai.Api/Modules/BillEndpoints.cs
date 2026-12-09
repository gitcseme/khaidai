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
        bool BillRequested);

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
        bool BuyerRequired);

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
        IReadOnlyList<PaidPaymentDto> Payments);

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

        staff.MapGet("/bill-requests", async (BillRequests requests) =>
                (await requests.Open()).Select(r => new BillRequestDto(r.TableId, r.Table, r.BillRequestedAt)))
            .RequirePermission(StaffPermission.WaiterCalls);

        var counter = app.MapStaffGroup("/api/staff/tables/{tableId:guid}")
            .RequirePermission(StaffPermission.PaymentsAndPhones);

        counter.MapGet("/bill", async (Guid tableId, BillPayments payments) =>
            await payments.View(tableId).Answer(bill => Results.Ok(ToDto(bill))));
        counter.MapPost("/payments", RecordPayment);
    }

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
        var outcome = await payments.Pay(
            tableId,
            new PaymentToRecord(
                request.Method ?? "",
                request.AmountPoisha,
                request.VatChallanNumber,
                request.BuyerName,
                request.BuyerBin),
            user.StaffHand());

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
        billRequested);

    private static StaffBillDto ToDto(StaffBill bill) => new(
        ToDto(bill.Bill, bill.BillRequested),
        bill.Payments.Select(ToDto).ToList(),
        bill.PaidPoisha,
        bill.OwedPoisha,
        bill.BuyerRequired);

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
            payments.Select(p => new PaidPaymentDto(p.Method.ToString(), p.AmountPoisha, p.PaidAt)).ToList());
    }

    private static PaymentDto ToDto(Payment payment) =>
        new(payment.Method.ToString(), payment.AmountPoisha, payment.PaidAt, payment.StaffName);

    private static BillSettingsDto ToDto(BillSetup setup) =>
        new(setup.Rules.VatPercent, setup.Rules.PricesIncludeVat, setup.Rules.ServiceChargePercent, setup.Bin);
}
