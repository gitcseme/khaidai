using System.Buffers.Text;
using System.Security.Cryptography;

namespace Khaidai.Api.Modules;

/// <summary>
/// Every Guest phone gets an anonymous, random 128-bit device token in an httpOnly cookie.
/// The app mirrors it in local storage and sends it back in a header if the cookie is ever lost.
/// No fingerprinting, no Guest accounts.
/// </summary>
public static class GuestDevice
{
    public const string CookieName = "kd_device";
    public const string HeaderName = "X-Device-Token";

    private const string ItemKey = "khaidai.device";
    private const int TokenBytes = 16;
    private const int TokenLength = 22; // 16 bytes in unpadded base64url

    public sealed record DeviceDto(string Token);

    public static string DeviceToken(this HttpContext http) => (string)http.Items[ItemKey]!;

    /// <summary>
    /// The token a request already carries, in its cookie or header; null when it has none. For a live hub
    /// connection, whose later requests (long polling) don't pass through this middleware's items.
    /// </summary>
    public static string? KnownDeviceToken(HttpContext http) =>
        http.Items[ItemKey] as string ?? Valid(http.Request.Cookies[CookieName]) ?? Valid(http.Request.Headers[HeaderName]);

    public static IApplicationBuilder UseGuestDevice(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            if (NeedsDeviceToken(http.Request))
            {
                http.Items[ItemKey] = ResolveToken(http);
            }

            await next();
        });

    public static void MapGuestDevice(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/device", (HttpContext http) => Results.Ok(new DeviceDto(http.DeviceToken())));

    private static bool NeedsDeviceToken(HttpRequest request) =>
        request.Path.StartsWithSegments("/api") || request.Path.StartsWithSegments("/hubs");

    /// <summary>Uses the cookie, else restores from the header, else issues a new token, and keeps the cookie set.</summary>
    private static string ResolveToken(HttpContext http)
    {
        var fromCookie = Valid(http.Request.Cookies[CookieName]);
        if (fromCookie is not null)
        {
            return fromCookie;
        }

        var token = Valid(http.Request.Headers[HeaderName]) ?? NewToken();

        http.Response.Cookies.Append(CookieName, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromDays(400),
            Path = "/",
        });

        return token;
    }

    private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    private static string? Valid(string? candidate)
    {
        if (string.IsNullOrEmpty(candidate) || candidate.Length != TokenLength)
        {
            return null;
        }

        try
        {
            return Base64Url.DecodeFromChars(candidate).Length == TokenBytes ? candidate : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
