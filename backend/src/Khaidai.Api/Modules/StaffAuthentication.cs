using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Khaidai.Core.Staff;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Khaidai.Api.Modules;

/// <summary>
/// Staff stay signed in through a server-side session: the device holds only a random token in an
/// httpOnly cookie. Every request (and every live hub connection) looks the session up again, so
/// a change to a Staff member's Roles counts at once.
/// </summary>
public sealed class StaffAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    StaffSessions sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Scheme = "StaffSession";
    public const string CookieName = "kd_staff";

    public static void SetCookie(HttpContext http, string token, DateTimeOffset expires) =>
        http.Response.Cookies.Append(CookieName, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Expires = expires,
            Path = "/",
        });

    public static void DeleteCookie(HttpContext http) =>
        http.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/" });

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Request.Cookies[CookieName];
        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }

        var resumed = await sessions.Resume(token);
        if (resumed is null)
        {
            return AuthenticateResult.NoResult();
        }

        if (resumed.RenewedUntil is { } renewedUntil)
        {
            SetCookie(Context, token, renewedUntil);
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(StaffClaims.From(resumed.Staff), Scheme));

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme));
    }
}

public static class StaffAuthorization
{
    /// <summary>The policy of sensitive actions: the PIN entered again on this device in the last 2 minutes.</summary>
    public const string StepUpPolicy = "StepUp";

    /// <summary>
    /// Asks for a recent PIN step-up on this device (Void, Discount, Clear Table, reopening a Bill,
    /// removing a phone). Combine with <see cref="RequirePermission{TBuilder}"/> for the Role check.
    /// </summary>
    public static TBuilder RequireStepUp<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(StepUpPolicy);

    /// <summary>Lets only signed-in Staff whose Roles allow <paramref name="permission"/> (the Role table).</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, StaffPermission permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(permission.ToString());
}

/// <summary>Met while this device's PIN step-up hasn't run out, by the app's clock.</summary>
public sealed class StepUpRequirement : IAuthorizationRequirement;

public sealed class StepUpHandler(TimeProvider clock) : AuthorizationHandler<StepUpRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, StepUpRequirement requirement)
    {
        if (context.User.StaffStepUpUntil() > clock.GetUtcNow())
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Reads the signed-in Staff member back out of a request's user.</summary>
public static class StaffClaims
{
    private const string SessionId = "khaidai.session";
    private const string RestaurantId = "khaidai.restaurant";
    private const string RestaurantSlug = "khaidai.restaurant-slug";
    private const string StepUpUntil = "khaidai.step-up-until";

    public static IEnumerable<Claim> From(SignedInStaff staff)
    {
        yield return new Claim(ClaimTypes.NameIdentifier, staff.StaffMemberId.ToString());
        yield return new Claim(ClaimTypes.Name, staff.Name);
        yield return new Claim(SessionId, staff.SessionId.ToString());
        yield return new Claim(RestaurantId, staff.RestaurantId.ToString());
        yield return new Claim(RestaurantSlug, staff.RestaurantSlug);

        if (staff.StepUpUntil is { } stepUpUntil)
        {
            yield return new Claim(StepUpUntil, stepUpUntil.ToString("O"), ClaimValueTypes.DateTime);
        }

        foreach (var role in RoleNames(staff.Roles))
        {
            yield return new Claim(ClaimTypes.Role, role);
        }
    }

    public static IReadOnlyList<string> RoleNames(StaffRoles roles) =>
        Enum.GetValues<StaffRoles>()
            .Where(r => r != StaffRoles.None && roles.HasFlag(r))
            .Select(r => r.ToString())
            .ToList();

    public static Guid StaffSessionId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(SessionId)!);

    public static Guid StaffRestaurantId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(RestaurantId)!);

    public static string StaffRestaurantSlug(this ClaimsPrincipal user) => user.FindFirstValue(RestaurantSlug)!;

    public static DateTimeOffset? StaffStepUpUntil(this ClaimsPrincipal user) =>
        user.FindFirstValue(StepUpUntil) is { } value
            ? DateTimeOffset.Parse(value, CultureInfo.InvariantCulture)
            : null;

    public static IReadOnlyList<string> StaffRoleNames(this ClaimsPrincipal user) =>
        user.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();

    public static StaffRoles HeldStaffRoles(this ClaimsPrincipal user) =>
        ParseRoles(user.StaffRoleNames()) ?? throw new InvalidOperationException("Not a Role in a Role claim.");

    /// <summary>The Roles named, spelled as <see cref="RoleNames"/> spells them; null if any name isn't one.</summary>
    public static StaffRoles? ParseRoles(IEnumerable<string> names)
    {
        var roles = StaffRoles.None;

        foreach (var name in names)
        {
            var role = Enum.GetValues<StaffRoles>()
                .FirstOrDefault(r => r != StaffRoles.None && r.ToString() == name);
            if (role == StaffRoles.None)
            {
                return null;
            }

            roles |= role;
        }

        return roles;
    }
}
