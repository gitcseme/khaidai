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
    TimeProvider clock,
    AdminSessions sessions)
    : SessionAuthentication(Cookie, options, logger, encoder, clock)
{
    public const string SchemeName = "AdminSession";
    public const string Policy = "KhaidaiAdmin";

    /// <summary>Sent only to the back-office API.</summary>
    public static readonly SessionCookie Cookie = new("kd_admin", "/api/admin");

    private const string SessionIdClaim = "khaidai.admin-session";

    public static Guid SessionId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(SessionIdClaim)!);

    protected override async Task<ResumedClaims?> Resume(string token)
    {
        if (await sessions.Resume(token) is not { } admin)
        {
            return null;
        }

        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, admin.KhaidaiAdminId.ToString()),
            new(ClaimTypes.Email, admin.Email),
            new(SessionIdClaim, admin.SessionId.ToString()),
        ];

        return new ResumedClaims(claims);
    }
}
