using Khaidai.Core;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>
/// The Tables screen: every Role reads each Table's current Table Code to tell Guests; Managers add and delete
/// Tables and print their QR cards.
/// </summary>
public static class TableEndpoints
{
    public sealed record TableRequest(string Label);

    /// <param name="Code">The Table Code Staff tell the Guests seated at this Table, 4 digits.</param>
    /// <param name="ShortUrl">What the Table's QR code encodes, printed under it too.</param>
    public sealed record TableDto(Guid Id, string Label, string Key, string Code, string ShortUrl);

    public static void MapTables(this IEndpointRouteBuilder app)
    {
        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var tables = app.MapStaffGroup("/api/staff/tables");

        tables.MapGet("", async (TableSetup setup, IConfiguration config) =>
                (await setup.List()).Select(t => ToDto(t, config)))
            .RequirePermission(StaffPermission.TableCodesAndMessages);

        tables.MapPost("", async (TableRequest request, TableSetup setup, IConfiguration config) =>
                await setup.Add(request.Label ?? "")
                    .Answer(t => Results.Created($"/api/staff/tables/{t.Id}", ToDto(t, config))))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        tables.MapDelete("/{id:guid}", async (Guid id, TableSetup setup) =>
                await setup.Delete(id).Answer(_ => Results.NoContent()))
            .RequirePermission(StaffPermission.RunTheRestaurant);

        tables.MapGet("/qr-cards.pdf", QrCards).RequirePermission(StaffPermission.RunTheRestaurant);
    }

    /// <summary>The print-ready QR cards of every Table in use, one per page.</summary>
    private static async Task<IResult> QrCards(TableSetup setup, IConfiguration config)
    {
        var (restaurant, tables) = await setup.QrCards();
        var pdf = QrCardsPdf.Make(restaurant, tables, t => ShortUrl(config, t));

        return Results.File(pdf, "application/pdf", $"{restaurant.Slug}-qr-cards.pdf");
    }

    /// <summary>
    /// The Table's short URL, which its QR code encodes: the Guest app's address (<c>GuestApp:BaseUrl</c>), then
    /// /t/ and the Table's key.
    /// </summary>
    public static string ShortUrl(IConfiguration config, Table table) => $"{GuestApp(config)}/t/{table.Key}";

    /// <summary>The Guest app's address (<c>GuestApp:BaseUrl</c>), which every link Guests open starts with.</summary>
    public static string GuestApp(IConfiguration config) =>
        (config["GuestApp:BaseUrl"]
            ?? throw new InvalidOperationException("GuestApp:BaseUrl, the Guest app's address, is not configured."))
        .TrimEnd('/');

    internal static TableDto ToDto(Table table, IConfiguration config) =>
        new(table.Id, table.Label, table.Key, table.Code, ShortUrl(config, table));
}
