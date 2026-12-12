namespace Khaidai.Core;

/// <summary>
/// What kind of refusal a module gives, so the Api answers every kind the same way. Plumbing only: the words
/// people read stay with their rule in their module.
/// </summary>
public enum RefusalKind
{
    /// <summary>There is no such thing here; with no message, nothing more is said.</summary>
    NotFound,

    /// <summary>What was sent breaks a rule; the message says which.</summary>
    Invalid,

    /// <summary>It clashes with how things stand now, such as a phone number already in use.</summary>
    Conflict,

    /// <summary>Whoever asked may not do this.</summary>
    NotAllowed,

    /// <summary>The phone number, PIN, email, password or code doesn't match.</summary>
    WrongCredentials,

    /// <summary>Too many wrong tries: the account is locked, until a time if one is known.</summary>
    LockedOut,

    /// <summary>It was here once and has been removed, such as a deleted Table.</summary>
    Gone,

    /// <summary>Too soon after the last one: it may be done again after a wait, which the refusal says.</summary>
    TooSoon,

    /// <summary>It isn't open yet, or not now, such as a Restaurant that hasn't gone live.</summary>
    NotOpen,
}

/// <summary>Why a module said no, in words for people, of a kind the Api maps to one answer.</summary>
/// <param name="TriesLeft">After a wrong try at a code, how many more are allowed before a lockout.</param>
/// <param name="RetryAfterSeconds">After a refusal for going too soon, how long to wait before trying again.</param>
/// <param name="Limit">
/// Which of Khaidai's fixed limits it hit, such as "RoundsPerPhone", so an app can say so in its own words.
/// </param>
public sealed record Refusal(
    RefusalKind Kind,
    string? Message,
    DateTimeOffset? LockedUntil = null,
    int? TriesLeft = null,
    int? RetryAfterSeconds = null,
    string? Limit = null)
{
    public static Refusal NotFound(string? message = null) => new(RefusalKind.NotFound, message);

    public static Refusal Invalid(string message, string? limit = null) =>
        new(RefusalKind.Invalid, message, Limit: limit);

    public static Refusal Conflict(string message, string? limit = null) =>
        new(RefusalKind.Conflict, message, Limit: limit);

    public static Refusal NotAllowed(string message) => new(RefusalKind.NotAllowed, message);

    public static Refusal WrongCredentials(string message, int? triesLeft = null) =>
        new(RefusalKind.WrongCredentials, message, TriesLeft: triesLeft);

    public static Refusal LockedOut(string message, DateTimeOffset? until) => new(RefusalKind.LockedOut, message, until);

    public static Refusal Gone(string message) => new(RefusalKind.Gone, message);

    public static Refusal NotOpen(string message) => new(RefusalKind.NotOpen, message);

    public static Refusal TooSoon(string message, int retryAfterSeconds, string limit) =>
        new(RefusalKind.TooSoon, message, RetryAfterSeconds: retryAfterSeconds, Limit: limit);
}

/// <summary>What a module did with a request: done, with <typeparamref name="T"/>, or refused, with why.</summary>
public abstract record Outcome<T>
{
    private Outcome()
    {
    }

    public sealed record Done(T Value) : Outcome<T>;

    public sealed record Refused(Refusal Refusal) : Outcome<T>;

    public static implicit operator Outcome<T>(T value) => new Done(value);

    public static implicit operator Outcome<T>(Refusal refusal) => new Refused(refusal);
}

/// <summary>Done, with nothing new to send back.</summary>
public sealed record Saved
{
    public static readonly Saved Now = new();

    private Saved()
    {
    }
}
