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

    public static string DeviceToken(this HttpContext http) => (string)http.Items[ItemKey]!;

    public static IApplicationBuilder UseGuestDevice(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        if (http.Request.Path.StartsWithSegments("/api") || http.Request.Path.StartsWithSegments("/hubs"))
        {
            var fromCookie = Valid(http.Request.Cookies[CookieName]);
            var token = fromCookie ?? Valid(http.Request.Headers[HeaderName]) ?? NewToken();
            if (fromCookie is null)
            {
                http.Response.Cookies.Append(CookieName, token, new CookieOptions
                {
                    HttpOnly = true,
                    Secure = http.Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    MaxAge = TimeSpan.FromDays(400),
                    Path = "/",
                });
            }
            http.Items[ItemKey] = token;
        }
        await next();
    });

    public static void MapGuestDevice(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/device", (HttpContext http) => Results.Ok(new { token = http.DeviceToken() }));

    private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

    private static string? Valid(string? candidate)
    {
        if (string.IsNullOrEmpty(candidate) || candidate.Length != 22) return null;
        try { return Base64Url.DecodeFromChars(candidate).Length == 16 ? candidate : null; }
        catch (FormatException) { return null; }
    }
}
