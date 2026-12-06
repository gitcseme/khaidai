using Khaidai.Core.Sessions;

namespace Khaidai.Core.Admin;

public abstract record AdminCheck
{
    public sealed record Right : AdminCheck;

    public sealed record Wrong : AdminCheck;

    public sealed record LockedOut(DateTimeOffset Until) : AdminCheck;
}

/// <summary>
/// A person on the Khaidai team who manages Restaurants. Signs in with email, password and a code from
/// an authenticator app; Khaidai Admin is not a Restaurant Role and belongs to no Restaurant.
/// </summary>
public sealed class KhaidaiAdmin : Entity
{
    public const int MinimumPasswordLength = 12;

    /// <summary>5 wrong attempts lock the account for 15 minutes, every time: no escalation, unlike a Staff PIN.</summary>
    public static readonly LockoutRule Lockouts = new(WrongTriesPerLockout: 5, LockoutTime: TimeSpan.FromMinutes(15));

    /// <summary>How long a setup link works.</summary>
    public static readonly TimeSpan SetupTime = TimeSpan.FromHours(24);

    /// <summary>Slower than a PIN's: a Khaidai Admin password guards every Restaurant at once.</summary>
    private const int PasswordIterations = 600_000;

    /// <summary>Compared against when the email is unknown, so both cases take as long.</summary>
    private static readonly string Decoy = SecretHash.Hash("decoy password", PasswordIterations);

    public required string Email { get; set; }

    /// <summary>Only ever a hash; null until a new Khaidai Admin finishes setup.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>The authenticator app's secret, in base32.</summary>
    public required string TotpSecret { get; set; }

    /// <summary>The time step of the last code used, so no code works twice.</summary>
    public long? LastTotpStep { get; set; }

    /// <summary>Wrong attempts since the last right one or the last lockout, and any timed lock.</summary>
    public Lockout Lockout { get; private set; } = new();

    /// <summary>The hash of the one-time setup link's token, while the new Khaidai Admin hasn't used it.</summary>
    public string? SetupTokenHash { get; set; }

    public DateTimeOffset? SetupUntil { get; set; }

    /// <summary>The first Khaidai Admin, from configuration, already set up.</summary>
    public static KhaidaiAdmin AddFirst(string email, string password, string totpSecret) => new()
    {
        Id = Guid.CreateVersion7(),
        Email = NormalizeEmail(email),
        PasswordHash = SecretHash.Hash(password, PasswordIterations),
        TotpSecret = totpSecret,
    };

    /// <summary>
    /// A Khaidai Admin added by another: they choose their own password and set up their authenticator from a
    /// one-time link, so whoever added them never knows either.
    /// </summary>
    public static (KhaidaiAdmin Admin, string SetupToken) AddWithSetupLink(string email, DateTimeOffset now)
    {
        var token = SessionToken.New();

        var admin = new KhaidaiAdmin
        {
            Id = Guid.CreateVersion7(),
            Email = NormalizeEmail(email),
            TotpSecret = Totp.NewSecret(),
            SetupTokenHash = SessionToken.HashOf(token),
            SetupUntil = now + SetupTime,
        };

        return (admin, token);
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static bool IsWellFormedEmail(string email) =>
        email.Split('@') is [{ Length: > 0 } local, { Length: > 2 } domain]
        && domain.Contains('.')
        && !email.Any(char.IsWhiteSpace)
        && local.Length + domain.Length < 254;

    /// <summary>Takes as long as <see cref="Check"/>, for an email nobody has.</summary>
    public static void CheckNobody(string password) => SecretHash.Matches(password, null, Decoy);

    /// <summary>
    /// Checks the password and the authenticator code together and counts the attempt: a locked account
    /// isn't checked at all, a wrong attempt counts toward a lockout, and a right one starts the count again.
    /// </summary>
    public AdminCheck Check(string password, string code, DateTimeOffset now)
    {
        if (Lockout.LockedAt(now) is { } lockedUntil)
        {
            return new AdminCheck.LockedOut(lockedUntil);
        }

        // Both are checked every time, so the answer's timing doesn't tell which one was wrong.
        var passwordRight = SecretHash.Matches(password, PasswordHash, Decoy);
        var step = UnusedStepOf(code, now);
        var right = passwordRight && step is not null;

        if (right)
        {
            LastTotpStep = step;
        }

        return Lockout.Count(right, now, Lockouts) switch
        {
            LockoutCount.Right => new AdminCheck.Right(),
            LockoutCount.JustLocked locked => new AdminCheck.LockedOut(locked.Until),
            _ => new AdminCheck.Wrong(),
        };
    }

    public bool IsWaitingForSetup(DateTimeOffset now) => SetupTokenHash is not null && now <= SetupUntil;

    /// <summary>Finishes setup: the password is chosen and the code shows the authenticator app is set up.</summary>
    public bool FinishSetup(string password, string code, DateTimeOffset now)
    {
        if (!IsWaitingForSetup(now) || UnusedStepOf(code, now) is not { } step)
        {
            return false;
        }

        PasswordHash = SecretHash.Hash(password, PasswordIterations);
        LastTotpStep = step;
        SetupTokenHash = null;
        SetupUntil = null;

        return true;
    }

    private long? UnusedStepOf(string code, DateTimeOffset now) =>
        Totp.StepOf(TotpSecret, code, now) is { } step && step > LastTotpStep.GetValueOrDefault(long.MinValue)
            ? step
            : null;
}
