using System.Security.Claims;
using Khaidai.Core;
using Khaidai.Core.Media;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;
using static Khaidai.Api.Modules.MenuEndpoints;

namespace Khaidai.Api.Modules;

/// <summary>
/// The Menu editor: a Manager edits their own Restaurant's Menu in the Staff app, and Khaidai Admin edits any
/// Restaurant's Menu from the back office with the same editor. Every change is recorded against who made it.
/// </summary>
public static class MenuEditorEndpoints
{
    /// <param name="ServingHours">When its Menu Items can be ordered at the Table; null for all day.</param>
    /// <param name="Colour">"#rrggbb" from the fixed palette; null keeps it, or gives a new Category the next in turn.</param>
    public sealed record CategoryRequest(Bilingual Name, ServingHoursDto? ServingHours, string? Colour);

    /// <param name="Language">"bn" or "en".</param>
    public sealed record DefaultLanguageRequest(string Language);

    /// <summary>A new order, as dragged: every Category, or every Menu Item of one Category, once each.</summary>
    public sealed record OrderRequest(IReadOnlyList<Guid> Ids);

    /// <param name="PricePoisha">Like all money, in poisha; a Menu Item is priced in whole taka, so ৳420 is 42000.</param>
    /// <param name="Tags">From the fixed list, each once: "Vegetarian", "ContainsBeef", "ContainsSeafood", "ContainsNuts".</param>
    /// <param name="SpiceLevel">From 0, not spicy, to 3; null when unsaid.</param>
    /// <param name="Recommended">Highlighted to Guests; a Restaurant has at most 5.</param>
    public sealed record MenuItemRequest(
        Guid CategoryId,
        Bilingual Name,
        Bilingual ShortDescription,
        Bilingual LongDescription,
        Bilingual Ingredients,
        long PricePoisha,
        int? ServesMin,
        int? ServesMax,
        bool Hidden,
        IReadOnlyList<OptionGroupRequest>? OptionGroups,
        IReadOnlyList<string>? Tags,
        int? SpiceLevel,
        bool Recommended);

    /// <summary>The Menu Item's Option Groups, all of them, in order: one left out is removed.</summary>
    /// <param name="Id">An Option Group the Menu Item has already, to keep; null for a new one.</param>
    /// <param name="MaxPicks">Pick-several only: at most this many Options; null for no maximum.</param>
    public sealed record OptionGroupRequest(
        Guid? Id,
        Bilingual Name,
        bool PickSeveral,
        bool Required,
        int? MaxPicks,
        IReadOnlyList<OptionRequest> Options);

    /// <param name="Id">An Option the group has already, to keep; null for a new one.</param>
    /// <param name="PriceAdditionPoisha">Added to the Menu Item's price: whole taka, in poisha.</param>
    /// <param name="ServesMin">With <paramref name="ServesMax"/>, the serves-N picking it gives; null to leave it.</param>
    public sealed record OptionRequest(
        Guid? Id,
        Bilingual Name,
        long PriceAdditionPoisha,
        int? ServesMin,
        int? ServesMax);

    /// <param name="DefaultLanguage">"en" or "bn".</param>
    /// <param name="MaxPhotosPerMenuItem">How many photos Khaidai Admin lets the Restaurant give each Menu Item.</param>
    public sealed record EditorMenuDto(
        string DefaultLanguage,
        IReadOnlyList<EditorCategoryDto> Categories,
        int MaxPhotosPerMenuItem);

    /// <param name="ThumbnailUrl">Null while the worker is still making its sizes; Guests don't see it until then.</param>
    public sealed record EditorPhotoDto(Guid Id, string? ThumbnailUrl);

    /// <param name="Editor">"Staff" or "KhaidaiAdmin".</param>
    /// <param name="By">The Staff member's name, or the Khaidai Admin's email.</param>
    public sealed record MenuEditDto(DateTimeOffset At, string Editor, string By, string What);

    public sealed record EditorCategoryDto(
        Guid Id,
        Bilingual Name,
        ServingHoursDto? ServingHours,
        IReadOnlyList<EditorItemDto> Items,
        string Colour);

    /// <param name="SoldOut">Marked Sold Out by Kitchen for the rest of the business day.</param>
    /// <param name="Photos">In order: the first is the Menu Item's thumbnail on the Menu.</param>
    public sealed record EditorItemDto(
        Guid Id,
        Guid CategoryId,
        Bilingual Name,
        Bilingual ShortDescription,
        Bilingual LongDescription,
        Bilingual Ingredients,
        long PricePoisha,
        int? ServesMin,
        int? ServesMax,
        bool Hidden,
        IReadOnlyList<OptionGroupDto> OptionGroups,
        IReadOnlyList<string> Tags,
        int? SpiceLevel,
        bool Recommended,
        bool SoldOut,
        IReadOnlyList<EditorPhotoDto> Photos);

    public static void MapMenuEditor(this IEndpointRouteBuilder app)
    {
        var staff = app.MapStaffGroup("/api/staff/menu").RequirePermission(StaffPermission.RunTheRestaurant);
        MapEditor(staff, StaffEditor);

        // Khaidai Admin's editor works for the Restaurant in the URL.
        var admin = app.MapAdminRestaurantGroup().MapGroup("/menu");
        MapEditor(admin, AdminEditor);
    }

    private static void MapEditor(RouteGroupBuilder menu, Func<ClaimsPrincipal, Editor> editorOf)
    {
        menu.MapGet("", async (MenuEditor editor, IMediaUrls urls) => ToDto(await editor.Load(), urls));

        menu.MapGet("/edits", async (MenuEditor editor) => (await editor.Edits())
            .Select(e => new MenuEditDto(e.At, e.EditorKind.ToString(), e.EditorName, e.What)));

        menu.MapPost("/categories", async (CategoryRequest request, ClaimsPrincipal user, MenuEditor editor) =>
            await Draft(request).Answer(draft => editor.AddCategory(editorOf(user), draft), CategoryAnswer));

        menu.MapPut(
            "/categories/{id:guid}",
            async (Guid id, CategoryRequest request, ClaimsPrincipal user, MenuEditor editor) =>
                await Draft(request).Answer(draft => editor.UpdateCategory(editorOf(user), id, draft), CategoryAnswer));

        menu.MapPut(
            "/items/{id:guid}",
            async (Guid id, MenuItemRequest request, ClaimsPrincipal user, MenuEditor editor, TimeProvider clock, IMediaUrls urls) =>
                await Draft(request).Answer(draft => editor.UpdateItem(editorOf(user), id, draft), ItemAnswer(clock, urls)));

        // The photo as the browser cropped and compressed it, as the request's whole body, typed by Content-Type.
        menu.MapPost(
            "/items/{id:guid}/photos",
            async (Guid id, HttpRequest request, ClaimsPrincipal user, MenuPhotos photos, IMediaUrls urls) =>
                await photos.Add(editorOf(user), id, await Upload(request), request.ContentType)
                    .Answer(photo => Results.Ok(ToDto(photo, urls))));

        menu.MapDelete(
            "/items/{id:guid}/photos/{photoId:guid}",
            async (Guid id, Guid photoId, ClaimsPrincipal user, MenuPhotos photos) =>
                await photos.Remove(editorOf(user), id, photoId).Answer(SavedAnswer));

        menu.MapPut(
            "/items/{id:guid}/photo-order",
            async (Guid id, OrderRequest request, ClaimsPrincipal user, MenuPhotos photos) =>
                await photos.Order(editorOf(user), id, request.Ids ?? []).Answer(SavedAnswer));

        menu.MapPut(
            "/default-language",
            async (DefaultLanguageRequest request, ClaimsPrincipal user, MenuEditor editor) =>
                Languages.Parse(request.Language) is { } language
                    ? await editor.SetDefaultLanguage(editorOf(user), language).Answer(SavedAnswer)
                    : Answers.Problem(Refusal.Invalid(Languages.Expected)));

        menu.MapPut("/category-order", async (OrderRequest request, ClaimsPrincipal user, MenuEditor editor) =>
            await editor.OrderCategories(editorOf(user), request.Ids ?? []).Answer(SavedAnswer));

        menu.MapPost(
            "/items",
            async (MenuItemRequest request, ClaimsPrincipal user, MenuEditor editor, TimeProvider clock, IMediaUrls urls) =>
                await Draft(request).Answer(draft => editor.AddItem(editorOf(user), draft), ItemAnswer(clock, urls)));

        menu.MapPut(
            "/categories/{id:guid}/item-order",
            async (Guid id, OrderRequest request, ClaimsPrincipal user, MenuEditor editor) =>
                await editor.OrderItems(editorOf(user), id, request.Ids ?? []).Answer(SavedAnswer));
    }

    /// <summary>The signed-in Staff member, as the Menu's edit history names them.</summary>
    public static Editor StaffEditor(ClaimsPrincipal user) => new(
        EditorKind.Staff,
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
        user.FindFirstValue(ClaimTypes.Name)!);

    private static Editor AdminEditor(ClaimsPrincipal user) => new(
        EditorKind.KhaidaiAdmin,
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
        user.FindFirstValue(ClaimTypes.Email)!);

    private static Outcome<CategoryDraft> Draft(CategoryRequest r)
    {
        if (r.ServingHours is not { } hours)
        {
            return new CategoryDraft(r.Name ?? Bilingual.None, Colour: r.Colour);
        }

        return (ServingHours.ParseClock(hours.From), ServingHours.ParseClock(hours.Until)) is ({ } from, { } until)
            ? new CategoryDraft(r.Name ?? Bilingual.None, new ServingHours(from, until), r.Colour)
            : Refusal.Invalid(ServingHours.ExpectedClock);
    }

    private static Outcome<MenuItemDraft> Draft(MenuItemRequest r)
    {
        if (MenuItemTagList.Parse(r.Tags ?? []) is not { } tags)
        {
            return Refusal.Invalid(MenuItemTagList.Expected);
        }

        return new MenuItemDraft(
            r.CategoryId,
            r.Name ?? Bilingual.None,
            r.ShortDescription ?? Bilingual.None,
            r.LongDescription ?? Bilingual.None,
            r.Ingredients ?? Bilingual.None,
            r.PricePoisha,
            r.ServesMin,
            r.ServesMax,
            r.Hidden,
            (r.OptionGroups ?? [])
                .Select(g => new OptionGroupDraft(
                    g.Id,
                    g.Name ?? Bilingual.None,
                    g.PickSeveral,
                    g.Required,
                    g.MaxPicks,
                    (g.Options ?? [])
                        .Select(o => new OptionDraft(o.Id, o.Name ?? Bilingual.None, o.PriceAdditionPoisha, o.ServesMin, o.ServesMax))
                        .ToList()))
                .ToList(),
            tags,
            r.SpiceLevel,
            r.Recommended);
    }

    /// <summary>
    /// The upload's bytes, read no further than one past the most a photo may have, so an oversized upload is
    /// refused by the photo rule (<see cref="MenuPhotos.MaxBytes"/>) without being read in full.
    /// </summary>
    private static async Task<byte[]> Upload(HttpRequest request)
    {
        using var bytes = new MemoryStream();
        var buffer = new byte[81_920];
        int read;
        while (bytes.Length <= MenuPhotos.MaxBytes
               && (read = await request.Body.ReadAsync(buffer, request.HttpContext.RequestAborted)) > 0)
        {
            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }

    /// <summary>A Category added or changed, as the editor shows it; its Menu Items aren't sent again.</summary>
    private static IResult CategoryAnswer(Category category) => Results.Ok(ToDto(category, []));

    private static Func<MenuItem, IResult> ItemAnswer(TimeProvider clock, IMediaUrls urls) =>
        item => Results.Ok(ToDto(item, clock.GetUtcNow(), urls));

    private static IResult SavedAnswer(Saved _) => Results.NoContent();

    private static EditorMenuDto ToDto(EditorMenu menu, IMediaUrls urls) => new(
        menu.DefaultLanguage.Code(),
        menu.Categories
            .Select(c => ToDto(c.Category, c.Items.Select(i => ToDto(i, menu.ReadAt, urls)).ToList()))
            .ToList(),
        menu.MaxPhotosPerMenuItem);

    private static EditorCategoryDto ToDto(Category c, IReadOnlyList<EditorItemDto> items) =>
        new(c.Id, c.Name, MenuEndpoints.ToDto(c.ServingHours), items, c.Colour);

    /// <summary>A photo as the editor shows it: its thumbnail once the worker has made it.</summary>
    private static EditorPhotoDto ToDto(MenuItemPhoto photo, IMediaUrls urls) =>
        new(photo.Id, photo.Ready ? urls.UrlOf(photo, MenuPhotoSize.Thumbnail) : null);

    private static EditorItemDto ToDto(MenuItem m, DateTimeOffset now, IMediaUrls urls) => new(
        m.Id,
        m.CategoryId,
        m.Name,
        m.ShortDescription,
        m.LongDescription,
        m.Ingredients,
        m.PricePoisha,
        m.ServesMin,
        m.ServesMax,
        m.Hidden,
        MenuEndpoints.ToDto(m.OptionGroups),
        m.Tags.Names(),
        m.SpiceLevel,
        m.Recommended,
        m.IsSoldOut(now),
        m.Photos.Select(p => ToDto(p, urls)).ToList());
}
