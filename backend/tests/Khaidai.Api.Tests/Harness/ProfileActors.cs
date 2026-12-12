using System.Net.Http.Json;

namespace Khaidai.Api.Tests.Harness;

// ---- The profile, Go live and Area list, as the Staff app, the back office and the Guest app see them ----

public sealed record LiveRequest(bool Live);

public sealed record OfflineRequest(bool Offline);

/// <summary>Opening a Restaurant to Guests, and taking it offline, as the apps see it.</summary>
public static class GoLiveScreens
{
    public const string LivePath = "/api/staff/live";

    /// <summary>An Owner or Manager flips Go live on the Settings screen, or back off.</summary>
    public static Task<HttpResponseMessage> GoLive(this StaffDevice device, bool live = true) =>
        device.Http.PutAsJsonAsync(LivePath, new LiveRequest(live));

    /// <summary>Khaidai Admin takes a Restaurant offline in the back office, or brings it back online.</summary>
    public static Task<HttpResponseMessage> TakeOffline(this AdminDevice device, string slug, bool offline = true) =>
        device.Http.PutAsJsonAsync($"{AdminDevice.RestaurantsPath}/{slug}/offline", new OfflineRequest(offline));
}

/// <param name="AreaId">From the Area list; null for none yet.</param>
public sealed record ProfileRequest(
    string NameEn,
    string NameBn,
    Guid? AreaId,
    string? Address,
    string? Phone,
    string? OpeningHours);

/// <param name="Slug">In its public link; only Khaidai Admin changes it.</param>
/// <param name="PublicUrl">Its public link, on the Guest app.</param>
/// <param name="LogoUrl">Its logo, square; null for none.</param>
/// <param name="CoverUrl">Its cover photo, as its public page shows it; null for none.</param>
/// <param name="Live">An Owner or Manager has flipped Go live.</param>
/// <param name="Offline">Khaidai Admin has taken it offline.</param>
/// <param name="ListedInFinder">Guests find it in the finder, once it is live and online.</param>
public sealed record ProfileDto(
    Bilingual Name,
    string Slug,
    string PublicUrl,
    Guid? AreaId,
    string? Address,
    string? Phone,
    string? OpeningHours,
    string? LogoUrl,
    string? CoverUrl,
    bool Live,
    bool Offline,
    bool ListedInFinder);

public sealed record SlugRequest(string Slug);

/// <param name="Area">The Area it is in; null until its Manager picks one.</param>
/// <param name="PreviewImageUrl">Its cover in the shape link previews show; null without a cover.</param>
/// <param name="Categories">The same Menu as at its Tables.</param>
public sealed record PublicRestaurantDto(
    Bilingual Name,
    string Slug,
    AreaDto? Area,
    string? Address,
    string? Phone,
    string? OpeningHours,
    string? LogoUrl,
    string? CoverUrl,
    string? PreviewImageUrl,
    string DefaultLanguage,
    IReadOnlyList<MenuCategoryDto> Categories);

/// <summary>A Guest opens a Restaurant's public link, khaidai.app/r/&lt;slug&gt;, from anywhere.</summary>
public static class PublicPages
{
    public static Task<HttpResponseMessage> OpenPublicPage(this GuestPhone phone, string slug) =>
        phone.Http.GetAsync($"/api/restaurants/{slug}");

    public static async Task<PublicRestaurantDto> PublicPage(this GuestPhone phone, string slug)
    {
        var response = await phone.OpenPublicPage(slug);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PublicRestaurantDto>())!;
    }
}

/// <summary>The profile on the Settings screen of the Staff app, for Owners and Managers.</summary>
public static class ProfileScreens
{
    public const string ProfilePath = "/api/staff/profile";

    public static async Task<ProfileDto> Profile(this StaffDevice device) =>
        (await device.Http.GetFromJsonAsync<ProfileDto>(ProfilePath))!;

    public static Task<HttpResponseMessage> ChangeProfile(this StaffDevice device, ProfileRequest request) =>
        device.Http.PutAsJsonAsync(ProfilePath, request);

    public static async Task<ProfileDto> ChangedProfile(this StaffDevice device, ProfileRequest request) =>
        await Read(await device.ChangeProfile(request));

    public static Task<HttpResponseMessage> UploadLogo(this StaffDevice device, PhotoFile photo) =>
        device.Upload("logo", photo);

    public static Task<HttpResponseMessage> UploadCover(this StaffDevice device, PhotoFile photo) =>
        device.Upload("cover", photo);

    public static async Task<ProfileDto> UploadedLogo(this StaffDevice device, PhotoFile photo) =>
        await Read(await device.UploadLogo(photo));

    public static async Task<ProfileDto> UploadedCover(this StaffDevice device, PhotoFile photo) =>
        await Read(await device.UploadCover(photo));

    public static Task<HttpResponseMessage> RemoveLogo(this StaffDevice device) =>
        device.Http.DeleteAsync($"{ProfilePath}/logo");

    /// <summary>Changes a Restaurant's slug from any device, signed in as anyone, to see who may.</summary>
    public static Task<HttpResponseMessage> PutSlugAsync(this HttpClient http, string slug, string newSlug) =>
        http.PutAsJsonAsync($"{AdminDevice.RestaurantsPath}/{slug}/slug", new SlugRequest(newSlug));

    /// <summary>Khaidai Admin changes a Restaurant's slug in the back office.</summary>
    public static Task<HttpResponseMessage> ChangeSlug(this AdminDevice device, string slug, string newSlug) =>
        device.Http.PutSlugAsync(slug, newSlug);

    /// <summary>The photo as the Settings screen sends it once the browser has cropped it: the request's body.</summary>
    private static Task<HttpResponseMessage> Upload(this StaffDevice device, string which, PhotoFile photo)
    {
        var content = new ByteArrayContent(photo.Bytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(photo.ContentType);

        return device.Http.PutAsync($"{ProfilePath}/{which}", content);
    }

    private static async Task<ProfileDto> Read(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<ProfileDto>())!;
    }
}

public sealed record AreaRequest(string CityEn, string CityBn, string NameEn, string NameBn);

/// <summary>One entry of the Area list: Dhaka › Dhanmondi.</summary>
public sealed record AreaDto(Guid Id, Bilingual City, Bilingual Name);

/// <summary>The Area list: Khaidai Admin keeps it in the back office; anyone reads it.</summary>
public static class AreaScreens
{
    public const string AreasPath = "/api/areas";

    public const string AdminAreasPath = "/api/admin/areas";

    public static async Task<IReadOnlyList<AreaDto>> Areas(this GuestPhone phone) =>
        (await phone.Http.GetFromJsonAsync<List<AreaDto>>(AreasPath))!;

    public static Task<HttpResponseMessage> AddArea(
        this AdminDevice device,
        string cityEn,
        string cityBn,
        string nameEn,
        string nameBn) =>
        device.Http.PostAreaAsync(cityEn, cityBn, nameEn, nameBn);

    /// <summary>Adds an Area from any device, signed in as anyone, to see who may.</summary>
    public static Task<HttpResponseMessage> PostAreaAsync(
        this HttpClient http,
        string cityEn,
        string cityBn,
        string nameEn,
        string nameBn) =>
        http.PostAsJsonAsync(AdminAreasPath, new AreaRequest(cityEn, cityBn, nameEn, nameBn));

    public static async Task<AreaDto> AddedArea(
        this AdminDevice device,
        string cityEn,
        string cityBn,
        string nameEn,
        string nameBn)
    {
        var response = await device.AddArea(cityEn, cityBn, nameEn, nameBn);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<AreaDto>())!;
    }

    public static Task<HttpResponseMessage> ChangeArea(
        this AdminDevice device,
        Guid id,
        string cityEn,
        string cityBn,
        string nameEn,
        string nameBn) =>
        device.Http.PutAsJsonAsync($"{AdminAreasPath}/{id}", new AreaRequest(cityEn, cityBn, nameEn, nameBn));

    public static Task<HttpResponseMessage> RemoveArea(this AdminDevice device, Guid id) =>
        device.Http.DeleteAsync($"{AdminAreasPath}/{id}");
}

/// <summary>A Restaurant as Khaidai Admin creates it in the back office, before it goes live.</summary>
public static class BackOffice
{
    /// <summary>
    /// A Restaurant Khaidai Admin has just created, whose first Owner has chosen their PIN and added Table 1: it
    /// hasn't gone live yet.
    /// </summary>
    public static async Task<SeededRestaurant> RestaurantFromBackOffice(this KhaidaiApp app, string nameEn = "Moon Biryani")
    {
        var slug = $"moon-{Guid.NewGuid():N}"[..20];
        var ownerPhone = Phones.New();
        var admin = await app.SignedInAdmin();
        (await admin.CreateRestaurant(slug, "Karim", ownerPhone, nameEn, "মুন বিরিয়ানি")).EnsureSuccessStatusCode();

        var owner = app.NewStaffDevice();
        (await owner.ChoosePin(ownerPhone, KhaidaiApp.StaffPin)).EnsureSuccessStatusCode();
        var table = await owner.AddedTable("1");

        return new SeededRestaurant(slug, table.Key, new Dictionary<string, Guid>(), ownerPhone);
    }
}
