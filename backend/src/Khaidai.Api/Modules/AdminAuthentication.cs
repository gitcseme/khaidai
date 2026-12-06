using System.Security.Claims;
using System.Text.Encodings.Web;
using Khaidai.Core.Admin;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Khaidai.Api.Modules;

/// <summary>
/// Khaidai Admin sessions, kept on the server like Staff sessions but separate from them: their own
/// cookie, sent only to the back-office API, and their own policy. Staff can never pass as a Khaidai Admin.
/// </summary>
public sealed class AdminAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AdminSessions sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Scheme = "AdminSession";
    public const string Policy = "KhaidaiAdmin";
    public const string CookieName = "kd_admin";

    private const string CookiePath = "/api/admin";
    private const string SessionIdClaim = "khaidai.admin-session";

    public static void SetCookie(HttpContext http, string token, TimeSpan maxAge) =>
        http.Response.Cookies.Append(CookieName, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            MaxAge = maxAge,
            Path = CookiePath,
        });

    public static void DeleteCookie(HttpContext http) =>
        http.Response.Cookies.Delete(CookieName, new CookieOptions { Path = CookiePath });

    public static Guid SessionId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(SessionIdClaim)!);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Request.Cookies[CookieName];
        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }

        var admin = await sessions.Resume(token);
        if (admin is null)
        {
            return AuthenticateResult.NoResult();
        }

        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, admin.KhaidaiAdminId.ToString()),
            new(ClaimTypes.Email, admin.Email),
            new(SessionIdClaim, admin.SessionId.ToString()),
        ];
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme));
    }
}
