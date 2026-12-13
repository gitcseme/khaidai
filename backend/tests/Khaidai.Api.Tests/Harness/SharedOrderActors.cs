using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The shared Order's API contract: what every phone at a Table sees ----

/// <summary>A Cart line as the phone publishes it: a Menu Item, its picked Options, a quantity and a note.</summary>
public sealed record CartLineDto(Guid MenuItemId, int Quantity, IReadOnlyList<Guid>? OptionIds = null, string? Note = null);

public sealed record CartRequest(IReadOnlyList<CartLineDto> Lines);

/// <param name="Me">The display name this phone joined with.</param>
/// <param name="Carts">The other Guests' Carts that have something in them; this phone's own stays on the phone.</param>
/// <param name="Rounds">Every Round of the Table's open Order, oldest first.</param>
public sealed record TableOrderDto(string Me, IReadOnlyList<GuestCartDto> Carts, IReadOnlyList<OrderRoundDto> Rounds);

/// <param name="GuestId">Stays the same for one phone through the visit, whatever its name.</param>
public sealed record GuestCartDto(Guid GuestId, string Guest, IReadOnlyList<CartLineDto> Lines);

/// <param name="By">The display name of the Guest who sent it; empty when Staff sent it.</param>
/// <param name="ByStaff">Whether Staff sent it for the Guests: the phones say "by Staff".</param>
/// <param name="Mine">Whether this phone sent it.</param>
/// <param name="Status">"WaitingForKitchen" once it has arrived, then "Cooking" and "Ready"; or "Voided".</param>
/// <param name="EtaMinutes">While Cooking, the ETA the Kitchen gave.</param>
/// <param name="ReadyInSeconds">While Cooking, how long until the ETA runs out, when this was read.</param>
public sealed record OrderRoundDto(
    Guid Id,
    string By,
    bool ByStaff,
    bool Mine,
    DateTimeOffset SentAt,
    string Status,
    int? EtaMinutes,
    int? ReadyInSeconds,
    IReadOnlyList<OrderLineDto> Lines);

/// <param name="Options">The picked Options' names, as they were when the Round arrived.</param>
/// <param name="Voided">Whether Staff Voided it: it stays on the list, crossed out, and counts toward nothing.</param>
public sealed record OrderLineDto(
    Guid Id,
    Guid MenuItemId,
    Bilingual Name,
    int Quantity,
    IReadOnlyList<Bilingual> Options,
    string? Note,
    bool Voided);

/// <summary>A Guest phone's view of the Order it shares with the rest of its Table.</summary>
public static class SharedOrder
{
    public static Task<HttpResponseMessage> PublishCart(this GuestPhone phone, string tableKey, params CartLineDto[] lines) =>
        phone.Http.PutAsJsonAsync($"/api/tables/{tableKey}/cart", new CartRequest(lines));

    public static Task<HttpResponseMessage> TableOrderResponse(this GuestPhone phone, string tableKey) =>
        phone.Http.GetAsync($"/api/tables/{tableKey}/order");

    public static async Task<TableOrderDto> TableOrder(this GuestPhone phone, string tableKey)
    {
        var response = await phone.TableOrderResponse(tableKey);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<TableOrderDto>())!;
    }

    /// <summary>The Guest app on this phone, listening for the Table's hints: HTTP for state, SignalR for hints.</summary>
    public static Task<TableScreen> OpenTableScreen(this GuestPhone phone, KhaidaiApp app, string tableKey) =>
        TableScreen.Open(app, phone, tableKey);
}

/// <summary>A Guest phone's live connection to its Table: it hears when something changed, then reloads.</summary>
public sealed class TableScreen : LiveScreen
{
    private TableScreen()
    {
    }

    public static Task<TableScreen> Open(KhaidaiApp app, GuestPhone phone, string tableKey) =>
        Watch(new TableScreen(), app, phone, "WatchTable", tableKey);
}
