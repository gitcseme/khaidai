using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The Tables screen's API contract: Managers set up Tables; every Role reads the Table Codes ----

public sealed record TableRequest(string Label);

/// <param name="Code">The Table Code Staff tell Guests at this Table, 4 digits.</param>
/// <param name="ShortUrl">What the Table's QR code encodes, printed under it too.</param>
public sealed record TableDto(Guid Id, string Label, string Key, string Code, string ShortUrl);

/// <param name="Name">The display name the Guest picks, so the others at the Table know which picks are theirs.</param>
public sealed record TableCodeRequest(string Code, string? Name);

/// <param name="Joined">Whether this phone has entered the Table Code for the Table's current visit.</param>
/// <param name="Name">The display name it joined with; null when it hasn't joined.</param>
/// <param name="Removed">Staff removed this phone from the visit's Order: it can't rejoin it.</param>
/// <param name="MovedTo">The key of the Table this phone's Order moved to, when Staff moved it.</param>
public sealed record JoinedDto(bool Joined, string? Name, bool Removed = false, string? MovedTo = null);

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
    /// <summary>Enters the Table Code with the display name the Guest picked.</summary>
    public static Task<HttpResponseMessage> EnterTableCode(
        this GuestPhone phone,
        string tableKey,
        string code,
        string? name = "Asha") =>
        phone.Http.PostAsJsonAsync($"/api/tables/{tableKey}/join", new TableCodeRequest(code, name));

    public static async Task<JoinedDto> Joined(this GuestPhone phone, string tableKey) =>
        (await phone.Http.GetFromJsonAsync<JoinedDto>($"/api/tables/{tableKey}/joined"))!;

    public static async Task<bool> IsJoined(this GuestPhone phone, string tableKey) =>
        (await phone.Joined(tableKey)).Joined;
}
