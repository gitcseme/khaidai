using Khaidai.Core;
using Khaidai.Core.Billing;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>
/// The Bill: how a Manager has it worked out, the Bill every phone at the Table sees, and "Ask for the Bill", which
/// lights the Table up for Waiters, Cashiers and Managers.
/// </summary>
public static class BillEndpoints
{
    /// <param name="VatPercent">0 (none), 5 or 15.</param>
    /// <param name="PricesIncludeVat">Menu prices include VAT: the Bill extracts it instead of adding it.</param>
    /// <param name="ServiceChargePercent">0 to 20, of the subtotal.</param>
    public sealed record BillSettingsDto(int VatPercent, bool PricesIncludeVat, int ServiceChargePercent);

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

    public static void MapBill(this IEndpointRouteBuilder app)
    {
        var table = app.MapTableGroup();

        table.MapGet("/bill", async (string tableKey, HttpContext http, TableBill bill) =>
            await bill.View(tableKey, http.DeviceToken()).Answer(view => Results.Ok(ToDto(view))));
        table.MapPost("/bill-request", AskForTheBill);

        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var staff = app.MapStaffGroup("/api/staff");

        staff.MapGet("/settings/bill", async (BillingSettings settings) => ToDto(await settings.Get()))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        staff.MapPut("/settings/bill", async (BillSettingsDto request, BillingSettings settings) =>
                await settings.Change(
                        new BillRules(request.VatPercent, request.PricesIncludeVat, request.ServiceChargePercent))
                    .Answer(r => Results.Ok(ToDto(r))))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        staff.MapGet("/bill-requests", async (BillRequests requests) =>
                (await requests.Open()).Select(r => new BillRequestDto(r.TableId, r.Table, r.BillRequestedAt)))
            .RequirePermission(StaffPermission.WaiterCalls);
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

    private static BillDto ToDto(TableBillView view)
    {
        var bill = view.Bill;

        return new BillDto(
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
            view.BillRequested);
    }

    private static BillSettingsDto ToDto(BillRules rules) =>
        new(rules.VatPercent, rules.PricesIncludeVat, rules.ServiceChargePercent);
}
