using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The Orders list: what was sold on a day, for Owners any day and Managers today ----

/// <summary>
/// The Orders of a range of calendar days, Bangladesh time: <paramref name="Count"/> paid Orders, and
/// <paramref name="TotalPoisha"/> the sum of their totals. Orders in progress, Cleared and reopened are listed
/// but count toward neither.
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

public static class OrdersListWork
{
    /// <summary>Today's Orders, or those of the days from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static Task<HttpResponseMessage> OrdersListResponse(
        this StaffDevice device,
        DateOnly? from = null,
        DateOnly? to = null) =>
        device.Http.GetAsync(
            from is null && to is null
                ? "/api/staff/orders"
                : $"/api/staff/orders?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

    public static async Task<OrdersListDto> OrdersList(this StaffDevice device, DateOnly? from = null, DateOnly? to = null)
    {
        var response = await device.OrdersListResponse(from, to);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<OrdersListDto>())!;
    }
}
