using System.Diagnostics;
using Khaidai.Core;
using Khaidai.Core.Data;
using Khaidai.Core.Ordering;
using Khaidai.Core.Tenancy;

namespace Khaidai.Api.Modules;

/// <summary>
/// The one seam that decides which Restaurant a request works for (ADR 0002). Every endpoint on Restaurant-owned
/// rows sits in one of these route groups, whose filter scopes the request's unit of work once, before the
/// endpoint runs; Core services only read <see cref="KhaidaiDb.RestaurantId"/>. Endpoint filters run after
/// authorization, so a request that may not pass is refused before any lookup.
/// </summary>
public static class RestaurantScope
{
    /// <summary>
    /// "/api/tables/{tableKey}": the Restaurant whose Table has this key; 404 if there is no such Table, 410 if a
    /// Manager has deleted it, so its QR code says the table no longer exists, and 503 while the Restaurant isn't
    /// open to Guests, so it says "Opening soon".
    /// </summary>
    public static RouteGroupBuilder MapTableGroup(this IEndpointRouteBuilder app) =>
        app.MapGroup("/api/tables/{tableKey}").AddEndpointFilter(async (context, next) =>
        {
            if (context.HttpContext.GetRouteValue("tableKey") is not string tableKey
                || !await Db(context).ScopeToRestaurantOfTable(tableKey))
            {
                return Results.NotFound();
            }

            var services = context.HttpContext.RequestServices;
            var refusal = await services.GetRequiredService<TableSetup>().WhyGone(tableKey)
                ?? await services.GetRequiredService<RestaurantOpening>().WhyClosed();

            return refusal is null ? await next(context) : Answers.Problem(refusal);
        });

    /// <summary>
    /// "/api/tables/{tableKey}" for a phone seated at the Table only: the Table group, then the request's phone must
    /// have entered the Table Code of the Table's current visit (403 otherwise). Its endpoints read the seat with
    /// <see cref="SeatedPhone(HttpContext)"/> and hand it to the guest-facing services, which take nothing else.
    /// </summary>
    public static RouteGroupBuilder MapSeatedPhoneGroup(this IEndpointRouteBuilder app) =>
        app.MapTableGroup().MapGroup("").AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var seat = await http.RequestServices.GetRequiredService<TableJoining>()
                .Seat((string)http.GetRouteValue("tableKey")!, http.DeviceToken());

            switch (seat)
            {
                case Outcome<SeatedPhone>.Done { Value: var seated }:
                    http.Items[SeatedPhoneKey] = seated;
                    return await next(context);
                case Outcome<SeatedPhone>.Refused refused:
                    return Answers.Problem(refused.Refusal);
                default:
                    throw new UnreachableException();
            }
        });

    /// <summary>The phone seated at the Table, as an endpoint of <see cref="MapSeatedPhoneGroup"/> was handed it.</summary>
    public static SeatedPhone SeatedPhone(this HttpContext http) => (SeatedPhone)http.Items[SeatedPhoneKey]!;

    private const string SeatedPhoneKey = "khaidai.seated-phone";

    /// <summary>
    /// "/api/restaurants/{slug}", for anyone: the Restaurant whose public link has this slug; 404 if there is none,
    /// and 503 while it isn't open to Guests, so the link says "Opening soon".
    /// </summary>
    public static RouteGroupBuilder MapPublicRestaurantGroup(this IEndpointRouteBuilder app) =>
        app.MapOpenToGuestsGroup("/api/restaurants/{slug}", "slug", (db, slug) => db.ScopeToRestaurantWithSlug(slug));

    /// <summary>
    /// "/api/plans/{planKey}", for anyone with the Plan's link: the Restaurant of the Plan with this key; 404 if there
    /// is no such Plan, and 503 while its Restaurant isn't open to Guests.
    /// </summary>
    public static RouteGroupBuilder MapPlanGroup(this IEndpointRouteBuilder app) =>
        app.MapOpenToGuestsGroup("/api/plans/{planKey}", "planKey", (db, key) => db.ScopeToRestaurantOfPlan(key));

    /// <summary>
    /// A group anyone may open, scoped by its route value <paramref name="routeValue"/>; 404 when
    /// <paramref name="scope"/> finds no Restaurant by it, and 503 while the Restaurant isn't open to Guests.
    /// </summary>
    private static RouteGroupBuilder MapOpenToGuestsGroup(
        this IEndpointRouteBuilder app,
        string pattern,
        string routeValue,
        Func<KhaidaiDb, string, Task<bool>> scope) =>
        app.MapGroup(pattern).AddEndpointFilter(async (context, next) =>
        {
            if (context.HttpContext.GetRouteValue(routeValue) is not string value || !await scope(Db(context), value))
            {
                return Results.NotFound();
            }

            var closed = await context.HttpContext.RequestServices.GetRequiredService<RestaurantOpening>().WhyClosed();

            return closed is null ? await next(context) : Answers.Problem(closed);
        });

    /// <summary>
    /// Signed-in Staff under <paramref name="prefix"/>: the Restaurant of the signed-in Staff member, from their
    /// session, never from the URL.
    /// </summary>
    public static RouteGroupBuilder MapStaffGroup(this IEndpointRouteBuilder app, string prefix) =>
        app.MapGroup(prefix).RequireAuthorization().AddEndpointFilter(async (context, next) =>
        {
            await Db(context).ScopeTo(context.HttpContext.User.StaffRestaurantId());

            return await next(context);
        });

    /// <summary>
    /// "/api/admin/restaurants/{slug}", for Khaidai Admin only: the Restaurant with this slug; 404 if there is none.
    /// </summary>
    public static RouteGroupBuilder MapAdminRestaurantGroup(this IEndpointRouteBuilder app) =>
        app.MapGroup("/api/admin/restaurants/{slug}")
            .RequireAuthorization(AdminAuthentication.Policy)
            .AddEndpointFilter(async (context, next) =>
                context.HttpContext.GetRouteValue("slug") is string slug
                && await Db(context).ScopeToRestaurantWithSlug(slug)
                    ? await next(context)
                    : Results.NotFound());

    private static KhaidaiDb Db(EndpointFilterInvocationContext context) =>
        context.HttpContext.RequestServices.GetRequiredService<KhaidaiDb>();
}
