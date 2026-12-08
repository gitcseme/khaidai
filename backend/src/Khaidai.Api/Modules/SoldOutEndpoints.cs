using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Data;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;

namespace Khaidai.Api.Modules;

/// <summary>
/// Kitchen (and Managers) mark Menu Items Sold Out for the rest of the business day, and back. Guests still see a
/// Sold Out Menu Item, but can't order it.
/// </summary>
public static class SoldOutEndpoints
{
    public sealed record SoldOutRequest(bool SoldOut);

    /// <summary>The Menu as Kitchen marks it: every Menu Item Guests see, by Category.</summary>
    public sealed record SoldOutCategoryDto(Guid Id, Bilingual Name, IReadOnlyList<SoldOutItemDto> Items);

    public sealed record SoldOutItemDto(Guid Id, Bilingual Name, bool SoldOut);

    public static void MapSoldOut(this IEndpointRouteBuilder app)
    {
        // The signed-in Staff member's own Restaurant: the session decides, never the URL.
        var kitchen = app.MapStaffGroup("/api/kitchen/menu").RequirePermission(StaffPermission.Kitchen);

        kitchen.MapGet("", async (SoldOutBoard board) => (await board.Sections())
            .Select(s => new SoldOutCategoryDto(
                s.Category.Id,
                s.Category.Name,
                s.Items.Select(i => new SoldOutItemDto(i.Id, i.Name, i.SoldOut)).ToList())));

        kitchen.MapPut(
            "/{id:guid}/sold-out",
            async (Guid id, SoldOutRequest request, ClaimsPrincipal user, SoldOutBoard board, KhaidaiDb db, LiveHints hints) =>
            {
                var outcome = await board.Mark(MenuEditorEndpoints.StaffEditor(user), id, request.SoldOut);
                if (outcome is Outcome<Saved>.Done)
                {
                    // Every Kitchen screen of the Restaurant reloads its Sold Out list.
                    await hints.KitchenSoldOutChanged(db.RestaurantId);
                }

                return outcome.Answer(_ => Results.NoContent());
            });
    }
}
