using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The Tables screen's API contract: Managers set up Tables; every Role reads the Table Codes ----

public sealed record TableRequest(string Label);

/// <param name="Code">The Table Code Staff tell Guests at this Table, 4 digits.</param>
/// <param name="ShortUrl">What the Table's QR code encodes, printed under it too.</param>
public sealed record TableDto(Guid Id, string Label, string Key, string Code, string ShortUrl);

public sealed record TableCodeRequest(string Code);

/// <param name="Joined">Whether this phone has entered the Table Code for the Table's current visit.</param>
public sealed record JoinedDto(bool Joined);

/// <summary>The Tables screen of the Staff app, on a device where a Staff member is signed in.</summary>
public static class TablesScreen
{
    public const string TablesPath = "/api/staff/tables";

    public static Task<HttpResponseMessage> TablesResponse(this StaffDevice device) => device.Http.GetAsync(TablesPath);

    public static async Task<IReadOnlyList<TableDto>> Tables(this StaffDevice device)
    {
        var response = await device.TablesResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<List<TableDto>>())!;
    }

    public static Task<HttpResponseMessage> AddTable(this StaffDevice device, string label) =>
        device.Http.PostAsJsonAsync(TablesPath, new TableRequest(label));

    public static async Task<TableDto> AddedTable(this StaffDevice device, string label)
    {
        var response = await device.AddTable(label);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<TableDto>())!;
    }

    public static Task<HttpResponseMessage> DeleteTable(this StaffDevice device, Guid id) =>
        device.Http.DeleteAsync($"{TablesPath}/{id}");

    public static Task<HttpResponseMessage> QrCardsResponse(this StaffDevice device) =>
        device.Http.GetAsync($"{TablesPath}/qr-cards.pdf");
}

/// <summary>A Guest phone at a Table: entering its Table Code joins the phone to the Table.</summary>
public static class TableCodeEntry
{
    public static Task<HttpResponseMessage> EnterTableCode(this GuestPhone phone, string tableKey, string code) =>
        phone.Http.PostAsJsonAsync($"/api/tables/{tableKey}/join", new TableCodeRequest(code));

    public static async Task<bool> IsJoined(this GuestPhone phone, string tableKey) =>
        (await phone.Http.GetFromJsonAsync<JoinedDto>($"/api/tables/{tableKey}/joined"))!.Joined;
}
