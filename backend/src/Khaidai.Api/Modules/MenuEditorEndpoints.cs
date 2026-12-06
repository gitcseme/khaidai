using System.Security.Claims;
using Khaidai.Core.Menu;
using Khaidai.Core.Staff;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>
/// The Menu editor: a Manager edits their own Restaurant's Menu in the Staff app, and Khaidai Admin edits any
/// Restaurant's Menu from the back office with the same editor. Every change is recorded against who made it.
/// </summary>
public static class MenuEditorEndpoints
{
    public sealed record CategoryRequest(Bilingual Name);

    /// <param name="Language">"bn" or "en".</param>
    public sealed record DefaultLanguageRequest(string Language);

    /// <summary>A new order, as dragged: every Category, or every Menu Item of one Category, once each.</summary>
    public sealed record OrderRequest(IReadOnlyList<Guid> Ids);

    /// <param name="PricePoisha">Like all money, in poisha; a Menu Item is priced in whole taka, so ৳420 is 42000.</param>
    public sealed record MenuItemRequest(
        Guid CategoryId,
        Bilingual Name,
        Bilingual ShortDescription,
        Bilingual LongDescription,
        Bilingual Ingredients,
        long PricePoisha,
        int? ServesMin,
        int? ServesMax,
        bool Hidden);

    /// <param name="DefaultLanguage">"en" or "bn".</param>
    public sealed record EditorMenuDto(string DefaultLanguage, IReadOnlyList<EditorCategoryDto> Categories);

    /// <param name="Editor">"Staff" or "KhaidaiAdmin".</param>
    /// <param name="By">The Staff member's name, or the Khaidai Admin's email.</param>
    public sealed record MenuEditDto(DateTimeOffset At, string Editor, string By, string What);

    public sealed record EditorCategoryDto(Guid Id, Bilingual Name, IReadOnlyList<EditorItemDto> Items);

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
        bool Hidden);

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
        menu.MapGet("", async (MenuEditor editor) => ToDto(await editor.Load()));

        menu.MapGet("/edits", async (MenuEditor editor) => (await editor.Edits())
            .Select(e => new MenuEditDto(e.At, e.EditorKind.ToString(), e.EditorName, e.What)));

        menu.MapPost("/categories", async (CategoryRequest request, ClaimsPrincipal user, MenuEditor editor) =>
            Answer(await editor.AddCategory(editorOf(user), request.Name ?? Bilingual.None)));

        menu.MapPut(
            "/categories/{id:guid}",
            async (Guid id, CategoryRequest request, ClaimsPrincipal user, MenuEditor editor) =>
                Answer(await editor.RenameCategory(editorOf(user), id, request.Name ?? Bilingual.None)));

        menu.MapPut(
            "/items/{id:guid}",
            async (Guid id, MenuItemRequest request, ClaimsPrincipal user, MenuEditor editor) =>
                Answer(await editor.UpdateItem(editorOf(user), id, Draft(request))));

        menu.MapPut(
            "/default-language",
            async (DefaultLanguageRequest request, ClaimsPrincipal user, MenuEditor editor) =>
                Languages.Parse(request.Language) is { } language
                    ? Answer(await editor.SetDefaultLanguage(editorOf(user), language))
                    : Results.Problem(
                        Languages.Expected,
                        statusCode: StatusCodes.Status422UnprocessableEntity));

        menu.MapPut("/category-order", async (OrderRequest request, ClaimsPrincipal user, MenuEditor editor) =>
            Answer(await editor.OrderCategories(editorOf(user), request.Ids ?? [])));

        menu.MapPost("/items", async (MenuItemRequest request, ClaimsPrincipal user, MenuEditor editor) =>
            Answer(await editor.AddItem(editorOf(user), Draft(request))));

        menu.MapPut(
            "/categories/{id:guid}/item-order",
            async (Guid id, OrderRequest request, ClaimsPrincipal user, MenuEditor editor) =>
                Answer(await editor.OrderItems(editorOf(user), id, request.Ids ?? [])));
    }

    private static Editor StaffEditor(ClaimsPrincipal user) => new(
        EditorKind.Staff,
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
        user.FindFirstValue(ClaimTypes.Name)!);

    private static Editor AdminEditor(ClaimsPrincipal user) => new(
        EditorKind.KhaidaiAdmin,
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!),
        user.FindFirstValue(ClaimTypes.Email)!);

    private static MenuItemDraft Draft(MenuItemRequest r) => new(
        r.CategoryId,
        r.Name ?? Bilingual.None,
        r.ShortDescription ?? Bilingual.None,
        r.LongDescription ?? Bilingual.None,
        r.Ingredients ?? Bilingual.None,
        r.PricePoisha,
        r.ServesMin,
        r.ServesMax,
        r.Hidden);

    private static IResult Answer(MenuEditResult result) => result switch
    {
        MenuEditResult.Done<Category> c => Results.Ok(ToDto(c.Value, [])),
        MenuEditResult.Done<MenuItem> m => Results.Ok(ToDto(m.Value)),
        MenuEditResult.Saved => Results.NoContent(),
        MenuEditResult.NotFound => Results.NotFound(),
        MenuEditResult.Invalid invalid =>
            Results.Problem(invalid.Reason, statusCode: StatusCodes.Status422UnprocessableEntity),
        _ => throw new InvalidOperationException($"Unhandled result {result}."),
    };

    private static EditorMenuDto ToDto(EditorMenu menu) => new(
        menu.DefaultLanguage.Code(),
        menu.Categories.Select(c => ToDto(c.Category, c.Items)).ToList());

    private static EditorCategoryDto ToDto(Category c, IEnumerable<MenuItem> items) =>
        new(c.Id, c.Name, items.Select(ToDto).ToList());

    private static EditorItemDto ToDto(MenuItem m) => new(
        m.Id,
        m.CategoryId,
        m.Name,
        m.ShortDescription,
        m.LongDescription,
        m.Ingredients,
        m.PricePoisha,
        m.ServesMin,
        m.ServesMax,
        m.Hidden);
}
