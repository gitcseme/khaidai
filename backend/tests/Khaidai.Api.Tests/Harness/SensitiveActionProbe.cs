using Khaidai.Api.Modules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Khaidai.Api.Tests.Harness;

/// <summary>
/// A stand-in sensitive action, until Void, Discount and the others exist (tickets #12, #15). It is
/// guarded by the app's own step-up policy, evaluated the way the authorization middleware does it:
/// 401 when nobody is signed in, 403 without a recent step-up, 204 when allowed.
/// </summary>
public sealed class SensitiveActionProbe : IStartupFilter
{
    public const string Path = "/test/sensitive-action";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Map(Path, probe => probe.Run(Respond));
        next(app);
    };

    private static async Task Respond(HttpContext http)
    {
        var policies = http.RequestServices.GetRequiredService<IAuthorizationPolicyProvider>();
        var evaluator = http.RequestServices.GetRequiredService<IPolicyEvaluator>();
        var policy = (await policies.GetPolicyAsync(StaffAuthorization.StepUpPolicy))!;

        var authenticated = await evaluator.AuthenticateAsync(policy, http);
        var authorized = await evaluator.AuthorizeAsync(policy, authenticated, http, resource: null);

        http.Response.StatusCode = authorized switch
        {
            { Succeeded: true } => StatusCodes.Status204NoContent,
            { Challenged: true } => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status403Forbidden,
        };
    }
}
