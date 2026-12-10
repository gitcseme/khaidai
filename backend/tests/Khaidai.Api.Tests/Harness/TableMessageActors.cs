using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- Table Messages' API contract: what Staff send from a Table's card, and what every phone there reads ----

/// <summary>A Table Message to send: one of the fixed presets, or free text.</summary>
/// <param name="Preset">"FoodLate", "ComeToCounter", "KitchenClosingSoon" or "ItemNoLongerAvailable".</param>
public sealed record TableMessageRequest(string? Preset, string? Text);

/// <summary>A Table Message as every phone at the Table reads it, signed by the Restaurant, never by a Staff name.</summary>
public sealed record TableMessageDto(Guid Id, string? Preset, string? Text, DateTimeOffset SentAt);

public static class TableMessageWork
{
    public static Task<HttpResponseMessage> SendTableMessage(
        this StaffDevice device,
        Guid tableId,
        TableMessageRequest message) =>
        device.Http.PostAsJsonAsync($"/api/staff/tables/{tableId}/messages", message);

    public static Task<HttpResponseMessage> SendPreset(this StaffDevice device, Guid tableId, string preset) =>
        device.SendTableMessage(tableId, new TableMessageRequest(preset, null));

    public static Task<HttpResponseMessage> SendText(this StaffDevice device, Guid tableId, string text) =>
        device.SendTableMessage(tableId, new TableMessageRequest(null, text));

    public static Task<HttpResponseMessage> TableMessagesResponse(this GuestPhone phone, string tableKey) =>
        phone.Http.GetAsync($"/api/tables/{tableKey}/messages");

    public static async Task<IReadOnlyList<TableMessageDto>> TableMessages(this GuestPhone phone, string tableKey)
    {
        var response = await phone.TableMessagesResponse(tableKey);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<List<TableMessageDto>>())!;
    }
}
