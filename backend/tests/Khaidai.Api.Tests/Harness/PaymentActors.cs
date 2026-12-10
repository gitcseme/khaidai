using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- Settling the Bill: a Cashier's Payments, the Bill number, and the paid Bill every phone keeps ----

/// <param name="Method">"Cash" or "Card".</param>
/// <param name="BuyerName">With <paramref name="BuyerBin"/>, required on the Payment that settles a Bill over Tk 25,000.</param>
public sealed record PaymentRequest(
    string Method,
    long AmountPoisha,
    string? VatChallanNumber = null,
    string? BuyerName = null,
    string? BuyerBin = null);

/// <param name="By">The Staff member who took it, by name as it was then.</param>
public sealed record PaymentDto(string Method, long AmountPoisha, DateTimeOffset PaidAt, string By);

/// <summary>A Payment as the phones see it on the paid Bill: no Staff name reaches the Guests.</summary>
public sealed record PaidPaymentDto(string Method, long AmountPoisha, DateTimeOffset PaidAt);

/// <summary>The open Order's Bill at the counter: what it comes to, what was paid toward it, and what is still owed.</summary>
/// <param name="BuyerRequired">Whether the Bill is over Tk 25,000, so the buyer's name and BIN are required.</param>
public sealed record StaffBillDto(
    BillDto Bill,
    IReadOnlyList<PaymentDto> Payments,
    long PaidPoisha,
    long OwedPoisha,
    bool BuyerRequired,
    string? DiscountReason = null);

/// <param name="Paid">Whether this Payment settled the Bill: it then has its number, and the Table its new code.</param>
public sealed record PaymentResultDto(bool Paid, long OwedPoisha, int? BillNumber, string? NewTableCode);

/// <summary>A paid Bill, laid out field by field the way the official VAT form is, without its name.</summary>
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
    long DiscountPoisha = 0);

/// <param name="UnitPricePoisha">The frozen Menu price, as the Guests saw it.</param>
/// <param name="UnitPriceBeforeVatPoisha">That price without VAT.</param>
/// <param name="TotalWithVatPoisha">The line's total, VAT included.</param>
public sealed record PaidBillLineDto(
    Bilingual Name,
    IReadOnlyList<Bilingual> Options,
    int Quantity,
    long UnitPricePoisha,
    long UnitPriceBeforeVatPoisha,
    int VatPercent,
    long VatPoisha,
    long TotalWithVatPoisha);

public static class PaymentWork
{
    public static Task<HttpResponseMessage> StaffBillResponse(this StaffDevice device, Guid tableId) =>
        device.Http.GetAsync($"/api/staff/tables/{tableId}/bill");

    public static async Task<StaffBillDto> StaffBill(this StaffDevice device, Guid tableId)
    {
        var response = await device.StaffBillResponse(tableId);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<StaffBillDto>())!;
    }

    public static Task<HttpResponseMessage> RecordPayment(this StaffDevice device, Guid tableId, PaymentRequest payment) =>
        device.Http.PostAsJsonAsync($"/api/staff/tables/{tableId}/payments", payment);

    public static async Task<PaymentResultDto> Recorded(this Task<HttpResponseMessage> recording)
    {
        var response = await recording;
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PaymentResultDto>())!;
    }

    /// <summary>The paid Bill of the visit this phone was at, kept on the phone after the Order closed.</summary>
    public static Task<HttpResponseMessage> PaidBillResponse(this GuestPhone phone, string tableKey) =>
        phone.Http.GetAsync($"/api/tables/{tableKey}/paid-bill");

    public static async Task<PaidBillDto> PaidBill(this GuestPhone phone, string tableKey)
    {
        var response = await phone.PaidBillResponse(tableKey);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PaidBillDto>())!;
    }

    /// <summary>A Round Staff send for the Guests at a Table, so it has an open Order to pay.</summary>
    public static async Task Ordered(this StaffDevice device, Guid tableId, params LineRequest[] lines) =>
        (await device.SendRoundForGuests(tableId, Guid.NewGuid(), lines)).EnsureSuccessStatusCode();
}
