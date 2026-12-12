using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The Menu editor's API contract, the same for a Manager and for Khaidai Admin ----

/// <summary>A text in English and Bangla; either may be missing.</summary>
public sealed record Bilingual(string? En, string? Bn);

/// <param name="ServingHours">When its Menu Items can be ordered; null for all day.</param>
/// <param name="Colour">"#rrggbb" from the fixed palette; null to keep it, or for a new one to get the next.</param>
public sealed record CategoryRequest(Bilingual Name, ServingHoursDto? ServingHours = null, string? Colour = null);

/// <summary>Serving Hours in Bangladesh time, "HH:mm"; <paramref name="Until"/> may be past midnight.</summary>
public sealed record ServingHoursDto(string From, string Until);

/// <param name="ServesMin">With <paramref name="ServesMax"/>: serves N (both equal) or a range; both null when unsaid.</param>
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
    IReadOnlyList<OptionGroupRequest>? OptionGroups = null,
    IReadOnlyList<string>? Tags = null,
    int? SpiceLevel = null,
    bool Recommended = false);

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
/// <param name="PriceAdditionPoisha">Added to the Menu Item's price; whole taka, in poisha.</param>
/// <param name="ServesMin">Overrides the Menu Item's serves-N when picked; null to leave it.</param>
public sealed record OptionRequest(
    Guid? Id,
    Bilingual Name,
    long PriceAdditionPoisha,
    int? ServesMin = null,
    int? ServesMax = null);

public sealed record OptionGroupDto(
    Guid Id,
    Bilingual Name,
    bool PickSeveral,
    bool Required,
    int? MaxPicks,
    IReadOnlyList<OptionDto> Options)
{
    /// <summary>The group as the editor sends it back unchanged, ids and all.</summary>
    public OptionGroupRequest AsRequest() => new(
        Id,
        Name,
        PickSeveral,
        Required,
        MaxPicks,
        Options.Select(o => new OptionRequest(o.Id, o.Name, o.PriceAdditionPoisha, o.ServesMin, o.ServesMax)).ToList());

    public OptionDto Option(string nameEn) => Options.Single(o => o.Name.En == nameEn);
}

public sealed record OptionDto(Guid Id, Bilingual Name, long PriceAdditionPoisha, int? ServesMin, int? ServesMax);

public sealed record OrderRequest(IReadOnlyList<Guid> Ids);

public sealed record DefaultLanguageRequest(string Language);

/// <param name="MaxPhotosPerMenuItem">How many photos Khaidai Admin lets the Restaurant give each Menu Item.</param>
public sealed record EditorMenuDto(
    string DefaultLanguage,
    IReadOnlyList<EditorCategoryDto> Categories,
    int MaxPhotosPerMenuItem,
    bool VideoAllowed);

public sealed record EditorCategoryDto(
    Guid Id,
    Bilingual Name,
    ServingHoursDto? ServingHours,
    IReadOnlyList<EditorItemDto> Items,
    string Colour);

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
    IReadOnlyList<EditorPhotoDto> Photos,
    EditorVideoDto? Video)
{
    public OptionGroupDto Group(string nameEn) => OptionGroups.Single(g => g.Name.En == nameEn);

    /// <summary>The Menu Item as the editor sends it back unchanged, ids and all.</summary>
    public MenuItemRequest AsRequest() => new(
        CategoryId,
        Name,
        ShortDescription,
        LongDescription,
        Ingredients,
        PricePoisha,
        ServesMin,
        ServesMax,
        Hidden,
        OptionGroups.Select(g => g.AsRequest()).ToList(),
        Tags,
        SpiceLevel,
        Recommended);
}

/// <param name="ThumbnailUrl">Null while the worker is still making its sizes.</param>
public sealed record EditorPhotoDto(Guid Id, string? ThumbnailUrl);

/// <param name="Seconds">How long it lasts, as uploaded.</param>
/// <param name="PosterAtSeconds">The moment its poster shows.</param>
/// <param name="PosterUrl">Null until the worker has made it; the old one meanwhile, after a change.</param>
/// <param name="PosterPending">The worker is still making the poster at <paramref name="PosterAtSeconds"/>.</param>
/// <param name="PlayUrl">Null while the worker is still making its sizes; Guests don't see it until then.</param>
public sealed record EditorVideoDto(
    Guid Id,
    double Seconds,
    double PosterAtSeconds,
    string? PosterUrl,
    bool PosterPending,
    string? PlayUrl);

public sealed record PosterRequest(double AtSeconds);

/// <param name="Editor">"Staff" or "KhaidaiAdmin".</param>
public sealed record MenuEditDto(DateTimeOffset At, string Editor, string By, string What);

public sealed record AdminRestaurantDto(string Slug, Bilingual Name);

/// <summary>The Menu editor, on a device where a Manager or a Khaidai Admin is signed in.</summary>
public sealed class MenuEditor(HttpClient http, string basePath)
{

    public Task<HttpResponseMessage> MenuResponse() => http.GetAsync(basePath);

    public async Task<EditorMenuDto> Menu() => await Read<EditorMenuDto>(await MenuResponse());

    public Task<HttpResponseMessage> AddCategory(Bilingual name) =>
        http.PostAsJsonAsync($"{basePath}/categories", new CategoryRequest(name));

    public Task<HttpResponseMessage> AddCategory(CategoryRequest category) =>
        http.PostAsJsonAsync($"{basePath}/categories", category);

    public async Task<EditorCategoryDto> AddedCategory(string? en, string? bn = null) =>
        await Read<EditorCategoryDto>(await AddCategory(new Bilingual(en, bn)));

    /// <summary>A Category whose Menu Items can be ordered from <paramref name="from"/> until <paramref name="until"/>.</summary>
    public async Task<EditorCategoryDto> AddedCategory(string en, string from, string until) =>
        await Read<EditorCategoryDto>(
            await AddCategory(new CategoryRequest(new Bilingual(en, null), new ServingHoursDto(from, until))));

    public Task<HttpResponseMessage> UpdateCategory(Guid id, CategoryRequest category) =>
        http.PutAsJsonAsync($"{basePath}/categories/{id}", category);

    public Task<HttpResponseMessage> RenameCategory(Guid id, Bilingual name) =>
        http.PutAsJsonAsync($"{basePath}/categories/{id}", new CategoryRequest(name));

    public Task<HttpResponseMessage> OrderCategories(params Guid[] ids) =>
        http.PutAsJsonAsync($"{basePath}/category-order", new OrderRequest(ids));

    public Task<HttpResponseMessage> AddItem(MenuItemRequest item) =>
        http.PostAsJsonAsync($"{basePath}/items", item);

    public async Task<EditorItemDto> AddedItem(MenuItemRequest item) => await Read<EditorItemDto>(await AddItem(item));

    /// <summary>Uploads a photo for a Menu Item, as the Menu editor does once the browser has cropped it.</summary>
    public Task<HttpResponseMessage> AddPhoto(Guid itemId, PhotoFile photo)
    {
        var content = new ByteArrayContent(photo.Bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(photo.ContentType);

        return http.PostAsync($"{basePath}/items/{itemId}/photos", content);
    }

    public async Task<EditorPhotoDto> AddedPhoto(Guid itemId, PhotoFile? photo = null) =>
        await Read<EditorPhotoDto>(await AddPhoto(itemId, photo ?? Photos.Dish()));

    public Task<HttpResponseMessage> RemovePhoto(Guid itemId, Guid photoId) =>
        http.DeleteAsync($"{basePath}/items/{itemId}/photos/{photoId}");

    /// <summary>Puts a Menu Item's photos in this order; the first is its thumbnail.</summary>
    public Task<HttpResponseMessage> OrderPhotos(Guid itemId, params Guid[] ids) =>
        http.PutAsJsonAsync($"{basePath}/items/{itemId}/photo-order", new OrderRequest(ids));

    /// <summary>Uploads a Menu Item's video, as the Menu editor does once the browser has trimmed it.</summary>
    public Task<HttpResponseMessage> AddVideo(Guid itemId, VideoFile video)
    {
        var content = new ByteArrayContent(video.Bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(video.ContentType);

        return http.PostAsync($"{basePath}/items/{itemId}/video", content);
    }

    public async Task<EditorVideoDto> AddedVideo(Guid itemId, VideoFile video) =>
        await Read<EditorVideoDto>(await AddVideo(itemId, video));

    public Task<HttpResponseMessage> RemoveVideo(Guid itemId) => http.DeleteAsync($"{basePath}/items/{itemId}/video");

    /// <summary>Shows the moment <paramref name="atSeconds"/> into the video as its poster.</summary>
    public Task<HttpResponseMessage> ChangePoster(Guid itemId, double atSeconds) =>
        http.PutAsJsonAsync($"{basePath}/items/{itemId}/video/poster", new PosterRequest(atSeconds));

    public async Task<EditorItemDto> Item(Guid itemId) =>
        (await Menu()).Categories.SelectMany(c => c.Items).Single(i => i.Id == itemId);

    public Task<HttpResponseMessage> UpdateItem(Guid id, MenuItemRequest item) =>
        http.PutAsJsonAsync($"{basePath}/items/{id}", item);

    public Task<HttpResponseMessage> OrderItems(Guid categoryId, params Guid[] ids) =>
        http.PutAsJsonAsync($"{basePath}/categories/{categoryId}/item-order", new OrderRequest(ids));

    public Task<HttpResponseMessage> SetDefaultLanguage(string language) =>
        http.PutAsJsonAsync($"{basePath}/default-language", new DefaultLanguageRequest(language));

    public Task<HttpResponseMessage> EditsResponse() => http.GetAsync($"{basePath}/edits");

    public async Task<IReadOnlyList<MenuEditDto>> Edits() => await Read<List<MenuEditDto>>(await EditsResponse());

    /// <summary>A Menu Item with an English name and a price, and nothing else said.</summary>
    public static MenuItemRequest Item(Guid categoryId, string nameEn, long pricePoisha) => new(
        categoryId,
        new Bilingual(nameEn, null),
        Empty,
        Empty,
        Empty,
        pricePoisha,
        null,
        null,
        Hidden: false);

    public static readonly Bilingual Empty = new(null, null);

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
}

public static class MenuEditorScreens
{
    public const string StaffMenuPath = "/api/staff/menu";

    /// <summary>The Menu editor of the Restaurant of whoever is signed in on this device.</summary>
    public static MenuEditor MenuEditor(this StaffDevice device) => new(device.Http, StaffMenuPath);

    /// <summary>The back office's Menu editor for one Restaurant.</summary>
    public static MenuEditor MenuEditor(this AdminDevice device, string slug) =>
        new(device.Http, $"{AdminDevice.RestaurantsPath}/{slug}/menu");

    public static async Task<IReadOnlyList<AdminRestaurantDto>> Restaurants(this AdminDevice device) =>
        (await device.Http.GetFromJsonAsync<List<AdminRestaurantDto>>(AdminDevice.RestaurantsPath))!;
}
