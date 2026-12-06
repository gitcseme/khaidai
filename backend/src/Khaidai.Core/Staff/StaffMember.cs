using Khaidai.Core.Sessions;
using Khaidai.Core.Tenancy;

namespace Khaidai.Core.Staff;

/// <summary>The Roles of the spec's Role table. One Staff member may hold several.</summary>
[Flags]
public enum StaffRoles
{
    None = 0,
    Kitchen = 1,
    Waiter = 2,
    Cashier = 4,
    Manager = 8,
    Owner = 16,
}

public abstract record PinCheck
{
    public sealed record Right : PinCheck;

    public sealed record Wrong : PinCheck;

    /// <summary>Locked until <paramref name="Until"/>, or until the PIN is cleared when it is null.</summary>
    public sealed record LockedOut(DateTimeOffset? Until) : PinCheck;
}

/// <summary>A person working for a Restaurant, who signs in with their phone number and a 4-digit PIN.</summary>
public sealed class StaffMember : Entity, IRestaurantOwned
{
    /// <summary>How long a new or cleared account can be claimed by choosing a PIN.</summary>
    public static readonly TimeSpan ClaimWindow = TimeSpan.FromHours(24);

    /// <summary>5 wrong PINs lock the account for 5 minutes.</summary>
    public static readonly LockoutRule Lockouts = new(WrongTriesPerLockout: 5, LockoutTime: TimeSpan.FromMinutes(5));

    public const int LockoutsUntilPinCleared = 3;

    public Guid RestaurantId { get; set; }

    public required string Name { get; set; }

    /// <summary>Unique across Khaidai: it is how a Staff member signs in from any device.</summary>
    public required string Phone { get; set; }

    public StaffRoles Roles { get; set; }

    /// <summary>Only ever a hash; null until the Staff member chooses their PIN.</summary>
    public string? PinHash { get; set; }

    /// <summary>Until when a PIN can be chosen; null once one is.</summary>
    public DateTimeOffset? ClaimableUntil { get; set; }

    /// <summary>Wrong PINs since the last right one or the last lockout, and any timed lock.</summary>
    public Lockout Lockout { get; private set; } = new();

    /// <summary>Lockouts since the last right PIN.</summary>
    public int LockoutsInARow { get; set; }

    /// <summary>Locked until a Manager (or Owner) clears the PIN, after too many lockouts in a row.</summary>
    public bool LockedUntilPinCleared { get; set; }

    /// <summary>
    /// When a Manager or Owner deactivated (removed) them. The account and its history stay, and so does the
    /// phone number; a deactivated Staff member can't sign in until someone reactivates them.
    /// </summary>
    public DateTimeOffset? DeactivatedAt { get; set; }

    public bool IsActive => DeactivatedAt is null;

    /// <summary>A new account, waiting for its Staff member to choose a PIN.</summary>
    public static StaffMember Add(Guid restaurantId, string name, string phone, StaffRoles roles, DateTimeOffset now)
    {
        var member = new StaffMember
        {
            Id = Guid.CreateVersion7(),
            RestaurantId = restaurantId,
            Name = name,
            Phone = PhoneNumber.Normalize(phone),
            Roles = roles,
        };

        member.ClearPin(now);

        return member;
    }

    public bool CanChoosePin(DateTimeOffset now) => IsActive && PinHash is null && now <= ClaimableUntil;

    public void ChoosePin(string pin, DateTimeOffset now)
    {
        if (!CanChoosePin(now))
        {
            throw new InvalidOperationException("This account's PIN can't be chosen now.");
        }

        PinHash = Pin.Hash(pin);
        ClaimableUntil = null;
    }

    /// <summary>
    /// Checks a PIN and counts it: a locked account isn't checked at all, a wrong PIN counts toward
    /// a lockout, and a right one starts the counts again.
    /// </summary>
    public PinCheck CheckPin(string pin, DateTimeOffset now)
    {
        if (LockedUntilPinCleared)
        {
            return new PinCheck.LockedOut(null);
        }

        if (Lockout.LockedAt(now) is { } lockedUntil)
        {
            return new PinCheck.LockedOut(lockedUntil);
        }

        var right = Pin.Matches(pin, PinHash);

        // Nothing to guess before a PIN is chosen, so there is nothing to count either.
        if (!right && PinHash is null)
        {
            return new PinCheck.Wrong();
        }

        switch (Lockout.Count(right, now, Lockouts))
        {
            case LockoutCount.Right:
                LockoutsInARow = 0;

                return new PinCheck.Right();

            case LockoutCount.JustLocked locked:
                // The guess that starts a lockout says so at once; lockouts in a row lock until the PIN is cleared.
                if (++LockoutsInARow < LockoutsUntilPinCleared)
                {
                    return new PinCheck.LockedOut(locked.Until);
                }

                Lockout.Clear();
                LockedUntilPinCleared = true;

                return new PinCheck.LockedOut(null);

            default:
                return new PinCheck.Wrong();
        }
    }

    public void Deactivate(DateTimeOffset now) => DeactivatedAt ??= now;

    /// <summary>Back on the team, with a PIN to choose afresh within the claim window.</summary>
    public void Reactivate(DateTimeOffset now)
    {
        DeactivatedAt = null;
        ClearPin(now);
    }

    /// <summary>Forgets the PIN and any lockout, so a new one is chosen within the claim window.</summary>
    public void ClearPin(DateTimeOffset now)
    {
        PinHash = null;
        ClaimableUntil = now + ClaimWindow;
        Lockout.Clear();
        LockoutsInARow = 0;
        LockedUntilPinCleared = false;
    }
}
