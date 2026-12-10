using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Ordering;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>
/// Table Messages: any Staff member sends one from a Table's card, and every phone at the Table reads it, signed by
/// the Restaurant.
/// </summary>
public static class TableMessageEndpoints
{
    /// <summary>A Table Message to send: one of the fixed presets, by name, or free text.</summary>
    /// <param name="Preset">"FoodLate", "ComeToCounter", "KitchenClosingSoon" or "ItemNoLongerAvailable".</param>
    /// <param name="Text">Up to 160 characters, when there is no preset.</param>
    public sealed record TableMessageRequest(string? Preset, string? Text);

    /// <summary>A Table Message as every phone at the Table reads it; no Staff name reaches the phones.</summary>
    public sealed record TableMessageDto(Guid Id, string? Preset, string? Text, DateTimeOffset SentAt);

    public static void MapTableMessages(this IEndpointRouteBuilder app)
    {
        app.MapTableGroup().MapGet("/messages", async (string tableKey, HttpContext http, TableMessages messages) =>
            await messages.AtTable(tableKey, http.DeviceToken())
                .Answer(list => Results.Ok(list.Select(m =>
                    new TableMessageDto(m.Id, m.Preset?.ToString(), m.Text, m.SentAt)))));

        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        app.MapStaffGroup("/api/staff/tables")
            .MapPost(
                "/{tableId:guid}/messages",
                async (
                    Guid tableId,
                    TableMessageRequest request,
                    ClaimsPrincipal user,
                    TableMessages messages,
                    LiveHints hints) =>
                    await TableMessageWords.From(request.Preset, request.Text).Answer(
                        async words =>
                        {
                            var sent = await messages.Send(tableId, words, user.StaffHand());
                            if (sent is Outcome<TableMessageSent>.Done { Value: var done })
                            {
                                await hints.TableChanged(done.Visit);
                            }

                            return sent;
                        },
                        _ => Results.NoContent()))
            .RequirePermission(StaffPermission.TableCodesAndMessages);
    }
}
