using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- Manager and Cashier actions: Discounts, Clear Table, reopened Bills, moved Orders and removed phones ----

/// <summary>A Discount on the whole Bill: a percentage or a fixed amount, never both, with a reason.</summary>
public sealed record DiscountRequest(int? Percent, long? AmountPoisha, string Reason);

public sealed record ReasonRequest(string Reason);

public sealed record MoveRequest(Guid ToTableId);

/// <summary>A paid or reopened Bill of a Table, by its number.</summary>
public sealed record TableBillRefDto(Guid OrderId, int Number);

/// <summary>A phone joined to a Table's visit, as Staff see it to remove a stranger's.</summary>
public sealed record JoinedPhoneDto(Guid Id, string Name, DateTimeOffset JoinedAt);

public static class TableActionWork
{
    public static Task<HttpResponseMessage> ApplyDiscount(
        this StaffDevice device,
        Guid orderId,
        DiscountRequest discount) =>
        device.Http.PostAsJsonAsync($"/api/staff/orders/{orderId}/discount", discount);

    public static Task<HttpResponseMessage> OrderBillResponse(this StaffDevice device, Guid orderId) =>
        device.Http.GetAsync($"/api/staff/orders/{orderId}/bill");

    public static async Task<StaffBillDto> OrderBill(this StaffDevice device, Guid orderId)
    {
        var response = await device.OrderBillResponse(orderId);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<StaffBillDto>())!;
    }

    public static Task<HttpResponseMessage> RecordOrderPayment(
        this StaffDevice device,
        Guid orderId,
        PaymentRequest payment) =>
        device.Http.PostAsJsonAsync($"/api/staff/orders/{orderId}/payments", payment);

    public static Task<HttpResponseMessage> ReopenBill(this StaffDevice device, Guid orderId, string reason) =>
        device.Http.PostAsJsonAsync($"/api/staff/orders/{orderId}/reopen", new ReasonRequest(reason));

    public static Task<HttpResponseMessage> ClearTable(this StaffDevice device, Guid tableId, string reason) =>
        device.Http.PostAsJsonAsync($"/api/staff/tables/{tableId}/clear", new ReasonRequest(reason));

    public static Task<HttpResponseMessage> MoveOrder(this StaffDevice device, Guid tableId, Guid toTableId) =>
        device.Http.PostAsJsonAsync($"/api/staff/tables/{tableId}/move", new MoveRequest(toTableId));

    public static Task<HttpResponseMessage> NewTableCode(this StaffDevice device, Guid tableId) =>
        device.Http.PostAsync($"/api/staff/tables/{tableId}/new-code", null);

    public static Task<HttpResponseMessage> JoinedPhonesResponse(this StaffDevice device, Guid tableId) =>
        device.Http.GetAsync($"/api/staff/tables/{tableId}/phones");

    public static async Task<IReadOnlyList<JoinedPhoneDto>> JoinedPhones(this StaffDevice device, Guid tableId)
    {
        var response = await device.JoinedPhonesResponse(tableId);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<List<JoinedPhoneDto>>())!;
    }

    public static Task<HttpResponseMessage> RemovePhone(
        this StaffDevice device,
        Guid tableId,
        Guid phoneId,
        string reason) =>
        device.Http.PostAsJsonAsync($"/api/staff/tables/{tableId}/phones/{phoneId}/remove", new ReasonRequest(reason));

    /// <summary>The PIN again on this device, before a sensitive action.</summary>
    public static async Task<StaffDevice> SteppedUp(this StaffDevice device)
    {
        (await device.StepUp(KhaidaiApp.StaffPin)).EnsureSuccessStatusCode();

        return device;
    }

    /// <summary>The id of the Table's open Order, as the Staff app's Table screen has it.</summary>
    public static async Task<Guid> OpenOrderId(this StaffDevice device, Guid tableId) =>
        (await device.TableOrder(tableId)).OrderId
        ?? throw new InvalidOperationException("The Table has no open Order.");
}
