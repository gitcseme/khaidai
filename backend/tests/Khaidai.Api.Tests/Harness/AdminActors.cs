using System.Net.Http.Json;
using OtpNet;

namespace Khaidai.Api.Tests.Harness;

// ---- Back-office API contract as the Staff app's back office sees it ----

public sealed record AdminSignInRequest(string Email, string Password, string Code);

public sealed record AdminMeDto(string Email);

public sealed record AddAdminRequest(string Email);

public sealed record AdminAddedDto(string SetupToken);

public sealed record AdminSetupDto(string Email, string TotpUri);

public sealed record AdminSetupRequest(string Password, string Code);

public sealed record NewOwnerRequest(string Name, string Phone);

public sealed record CreateRestaurantRequest(string NameEn, string NameBn, string Slug, NewOwnerRequest Owner);

public sealed record RestaurantCreatedDto(string Slug);

/// <summary>A Khaidai Admin added through the back office, who has set up their password and authenticator.</summary>
public sealed record SeededAdmin(string Email, string Password, Authenticator Authenticator);

/// <summary>A Khaidai Admin's browser, on the back office.</summary>
public sealed class AdminDevice(KhaidaiApp app) : Device(app)
{
    public const string MePath = "/api/admin/me";

    public Task<HttpResponseMessage> SignIn(string email, string password, string code) =>
        Http.PostAsJsonAsync("/api/admin/sign-in", new AdminSignInRequest(email, password, code));

    public Task<HttpResponseMessage> SignOut() => Http.PostAsync("/api/admin/sign-out", null);

    public Task<HttpResponseMessage> MeResponse() => Http.GetAsync(MePath);

    public Task<HttpResponseMessage> AddAdmin(string email) =>
        Http.PostAsJsonAsync("/api/admin/admins", new AddAdminRequest(email));

    public const string RestaurantsPath = "/api/admin/restaurants";

    public Task<HttpResponseMessage> CreateRestaurant(
        string slug,
        string ownerName,
        string ownerPhone,
        string nameEn = "Star Kabab",
        string nameBn = "স্টার কাবাব") =>
        Http.PostAsJsonAsync(
            RestaurantsPath,
            new CreateRestaurantRequest(nameEn, nameBn, slug, new NewOwnerRequest(ownerName, ownerPhone)));

    /// <summary>Opening a setup link: what it is for, and the QR code for the authenticator app.</summary>
    public Task<HttpResponseMessage> OpenSetup(string setupToken) => Http.GetAsync($"/api/admin/setup/{setupToken}");

    public Task<HttpResponseMessage> FinishSetup(string setupToken, string password, string code) =>
        Http.PostAsJsonAsync($"/api/admin/setup/{setupToken}", new AdminSetupRequest(password, code));

    /// <summary>Adds a Khaidai Admin and returns the setup link's token, to hand to them.</summary>
    public async Task<string> AddedAdminSetupToken(string email)
    {
        var response = await AddAdmin(email);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<AdminAddedDto>())!.SetupToken;
    }

    public async Task<AdminMeDto> Me()
    {
        var response = await MeResponse();
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<AdminMeDto>())!;
    }
}

/// <summary>A Khaidai Admin's authenticator app, holding the secret from their QR code.</summary>
public sealed class Authenticator(KhaidaiApp app, string base32Secret)
{
    /// <summary>Scans the QR code a Khaidai Admin is shown at setup.</summary>
    public static Authenticator Scan(KhaidaiApp app, string totpUri)
    {
        var query = new Uri(totpUri).Query.TrimStart('?').Split('&');
        var secret = query.Single(p => p.StartsWith("secret=", StringComparison.Ordinal))["secret=".Length..];

        return new Authenticator(app, Uri.UnescapeDataString(secret));
    }

    /// <summary>The code the app shows right now, by the app's clock.</summary>
    public string Code() =>
        new Totp(Base32Encoding.ToBytes(base32Secret)).ComputeTotp(app.Clock.GetUtcNow().UtcDateTime);

    /// <summary>A code from <paramref name="ago"/>, as if read off the phone a while back.</summary>
    public string CodeFrom(TimeSpan ago) =>
        new Totp(Base32Encoding.ToBytes(base32Secret)).ComputeTotp((app.Clock.GetUtcNow() - ago).UtcDateTime);
}
