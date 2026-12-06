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
}

/// <summary>Why a module said no, in words for people, of a kind the Api maps to one answer.</summary>
public sealed record Refusal(RefusalKind Kind, string? Message, DateTimeOffset? LockedUntil = null)
{
    public static Refusal NotFound(string? message = null) => new(RefusalKind.NotFound, message);

    public static Refusal Invalid(string message) => new(RefusalKind.Invalid, message);

    public static Refusal Conflict(string message) => new(RefusalKind.Conflict, message);

    public static Refusal NotAllowed(string message) => new(RefusalKind.NotAllowed, message);

    public static Refusal WrongCredentials(string message) => new(RefusalKind.WrongCredentials, message);

    public static Refusal LockedOut(string message, DateTimeOffset? until) => new(RefusalKind.LockedOut, message, until);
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
