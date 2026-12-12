using System.Diagnostics;
using Khaidai.Core;

namespace Khaidai.Api.Modules;

/// <summary>
/// The one module that turns a module's refusal into HTTP: each kind of refusal always gets the same status, its
/// message goes in the ProblemDetails "detail" the apps show, a lockout says until when, a wrong code how many tries
/// are left, a fixed limit which one it was, and a refusal for going too soon how long to wait. A not-found with no
/// message is a bare 404.
/// </summary>
public static class Answers
{
    /// <summary>Answers with <paramref name="done"/> when it was done, or with the refusal.</summary>
    public static IResult Answer<T>(this Outcome<T> outcome, Func<T, IResult> done) => outcome switch
    {
        Outcome<T>.Done d => done(d.Value),
        Outcome<T>.Refused r => Problem(r.Refusal),
        _ => throw new UnreachableException($"An outcome is done or refused, not {outcome}."),
    };

    /// <summary>Answers with <paramref name="done"/> once the work is done, or with the refusal.</summary>
    public static async Task<IResult> Answer<T>(this Task<Outcome<T>> outcome, Func<T, IResult> done) =>
        (await outcome).Answer(done);

    /// <summary>
    /// Answers with the refusal when the request itself didn't make sense; otherwise does <paramref name="then"/>
    /// with what it said, and answers with that.
    /// </summary>
    public static async Task<IResult> Answer<TRequest, T>(
        this Outcome<TRequest> request,
        Func<TRequest, Task<Outcome<T>>> then,
        Func<T, IResult> done) => request switch
    {
        Outcome<TRequest>.Done d => (await then(d.Value)).Answer(done),
        Outcome<TRequest>.Refused r => Problem(r.Refusal),
        _ => throw new UnreachableException($"An outcome is done or refused, not {request}."),
    };

    /// <summary>The HTTP answer to a refusal: its kind's status, with its message as the ProblemDetails detail.</summary>
    public static IResult Problem(Refusal refusal)
    {
        if (refusal is { Kind: RefusalKind.NotFound, Message: null })
        {
            return Results.NotFound();
        }

        var extensions = new Dictionary<string, object?>();
        if (refusal.LockedUntil is { } until)
        {
            extensions["lockedUntil"] = until;
        }

        if (refusal.TriesLeft is { } triesLeft)
        {
            extensions["triesLeft"] = triesLeft;
        }

        if (refusal.RetryAfterSeconds is { } retryAfterSeconds)
        {
            extensions["retryAfterSeconds"] = retryAfterSeconds;
        }

        if (refusal.Limit is { } limit)
        {
            extensions["limit"] = limit;
        }

        return Results.Problem(refusal.Message, statusCode: StatusOf(refusal.Kind), extensions: extensions);
    }

    private static int StatusOf(RefusalKind kind) => kind switch
    {
        RefusalKind.NotFound => StatusCodes.Status404NotFound,
        RefusalKind.Invalid => StatusCodes.Status422UnprocessableEntity,
        RefusalKind.Conflict => StatusCodes.Status409Conflict,
        RefusalKind.NotAllowed => StatusCodes.Status403Forbidden,
        RefusalKind.WrongCredentials => StatusCodes.Status401Unauthorized,
        RefusalKind.LockedOut => StatusCodes.Status423Locked,
        RefusalKind.Gone => StatusCodes.Status410Gone,
        RefusalKind.TooSoon => StatusCodes.Status429TooManyRequests,
        RefusalKind.NotOpen => StatusCodes.Status503ServiceUnavailable,
        _ => throw new UnreachableException($"No HTTP answer for a refusal of kind {kind}."),
    };
}
