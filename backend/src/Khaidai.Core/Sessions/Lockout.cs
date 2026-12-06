namespace Khaidai.Core.Sessions;

/// <summary>How many wrong tries in a row lock an account, and for how long.</summary>
public sealed record LockoutRule(int WrongTriesPerLockout, TimeSpan LockoutTime);

/// <summary>What one try did to an account's lockout.</summary>
public abstract record LockoutCount
{
    /// <summary>The try was right; the wrong tries start again from none.</summary>
    public sealed record Right : LockoutCount;

    /// <summary>The try was wrong, and counted; the account isn't locked yet.</summary>
    public sealed record Wrong : LockoutCount;

    /// <summary>This wrong try started a lockout, until <paramref name="Until"/>.</summary>
    public sealed record JustLocked(DateTimeOffset Until) : LockoutCount;
}

/// <summary>
/// Counts wrong tries at a secret and locks the account for a while after too many. Only the count and the
/// timed lock live here; anything a sign-in adds on top (such as Staff lockouts escalating) stays in its module.
/// </summary>
public sealed class Lockout
{
    /// <summary>Wrong tries since the last right one or the last lockout.</summary>
    public int WrongTries { get; private set; }

    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>Until when the account is locked, as of <paramref name="now"/>; null if it isn't.</summary>
    public DateTimeOffset? LockedAt(DateTimeOffset now) => now < LockedUntil ? LockedUntil : null;

    /// <summary>
    /// Counts one try: a right one starts the count again, and the wrong one that reaches the rule's limit
    /// locks the account and says so at once. Check <see cref="LockedAt"/> first: a locked account isn't tried.
    /// </summary>
    public LockoutCount Count(bool right, DateTimeOffset now, LockoutRule rule)
    {
        if (right)
        {
            Clear();

            return new LockoutCount.Right();
        }

        if (++WrongTries < rule.WrongTriesPerLockout)
        {
            return new LockoutCount.Wrong();
        }

        WrongTries = 0;
        LockedUntil = now + rule.LockoutTime;

        return new LockoutCount.JustLocked(LockedUntil.Value);
    }

    /// <summary>Forgets the wrong tries and any lock.</summary>
    public void Clear()
    {
        WrongTries = 0;
        LockedUntil = null;
    }
}
