using System.Security.Claims;
using System.Text.Encodings.Web;
using Khaidai.Core.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Khaidai.Api.Modules;

/// <summary>
/// The httpOnly cookie a device keeps a session's token in, sent only to <paramref name="Path"/>. It lasts by
/// Max-Age, which the browser counts from now, so the app's clock never decides when the browser drops it.
/// </summary>
public sealed record SessionCookie(string Name, string Path)
{
    public string? Read(HttpContext http) => http.Request.Cookies[Name];

    public void Set(HttpContext http, string token, TimeSpan maxAge) =>
        http.Response.Cookies.Append(Name, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            MaxAge = maxAge,
            Path = Path,
        });

    /// <summary>Answers a sign-in: the device gets the session just started, for as long as the session lasts.</summary>
    public IResult SignedIn(HttpContext http, SessionStarted started, TimeProvider clock)
    {
        Set(http, started.Token, started.ExpiresAt - clock.GetUtcNow());

        return Results.Ok();
    }

    public void Delete(HttpContext http) => http.Response.Cookies.Delete(Name, new CookieOptions { Path = Path });
}

/// <summary>Who a session's token signs in, and until when its cookie should now last if the session slid on.</summary>
public sealed record ResumedClaims(IEnumerable<Claim> Claims, DateTimeOffset? RenewedUntil = null);

/// <summary>
/// Signs a request in through a server-side session: the device holds only a random token in a
/// <see cref="SessionCookie"/>, and every request looks the session up again. Each sign-in derives its own
/// scheme with its own cookie and lookup (ADR 0004); only this plumbing is shared.
/// </summary>
public abstract class SessionAuthentication(
    SessionCookie cookie,
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Who is signed in with this token; null if nobody is.</summary>
    protected abstract Task<ResumedClaims?> Resume(string token);

    protected sealed override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = cookie.Read(Context);
        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }

        var resumed = await Resume(token);
        if (resumed is null)
        {
            return AuthenticateResult.NoResult();
        }

        if (resumed.RenewedUntil is { } renewedUntil)
        {
            cookie.Set(Context, token, renewedUntil - clock.GetUtcNow());
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(resumed.Claims, Scheme.Name));

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }
}
