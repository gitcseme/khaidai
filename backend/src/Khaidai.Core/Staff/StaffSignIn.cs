using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Khaidai.Core.Staff;

public abstract record SignInResult
{
    /// <summary>Signed in: <paramref name="Token"/> goes to the device in a cookie.</summary>
    public sealed record SignedIn(string Token) : SignInResult;

    public sealed record WrongPhoneOrPin : SignInResult;

    /// <summary>No PIN can be chosen for this phone number: unknown, already chosen, or too late.</summary>
    public sealed record CantChoosePin : SignInResult;

    public sealed record MalformedPin : SignInResult;

    /// <summary>The PIN was entered again on a signed-in device: sensitive actions are allowed there for now.</summary>
    public sealed record SteppedUp : SignInResult;

    /// <summary>A wrong PIN at step-up, where the phone number is already known.</summary>
    public sealed record WrongPin : SignInResult;

    /// <summary>Too many wrong PINs: locked until <paramref name="Until"/>, or until the PIN is cleared.</summary>
    public sealed record LockedOut(DateTimeOffset? Until) : SignInResult;
}

/// <summary>
/// Every check of a Staff PIN: signing in, choosing one and stepping up. Each locks the account's row
/// for its duration, so attempts on one account are counted one after another, however many arrive at once.
/// </summary>
public sealed class StaffSignIn(KhaidaiDb db, TimeProvider clock)
{
    public async Task<SignInResult> SignIn(string phone, string pin)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var member = await LockAccount(phone);

        if (member is not { IsActive: true })
        {
            Pin.Matches(pin, null); // takes as long as a real check, so timing doesn't reveal phone numbers

            return new SignInResult.WrongPhoneOrPin();
        }

        var check = member.CheckPin(pin, clock.GetUtcNow());
        if (check is PinCheck.Right)
        {
            return await StartSession(member, transaction);
        }

        await Commit(transaction);

        return check is PinCheck.LockedOut locked
            ? new SignInResult.LockedOut(locked.Until)
            : new SignInResult.WrongPhoneOrPin();
    }

    /// <summary>Claims a new or cleared account by choosing its PIN, which also signs in.</summary>
    public async Task<SignInResult> ChoosePin(string phone, string pin)
    {
        if (!Pin.IsWellFormed(pin))
        {
            return new SignInResult.MalformedPin();
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var member = await LockAccount(phone);
        var now = clock.GetUtcNow();

        if (member is null || !member.CanChoosePin(now))
        {
            return new SignInResult.CantChoosePin();
        }

        member.ChoosePin(pin, now);

        return await StartSession(member, transaction);
    }

    /// <summary>
    /// Entering the PIN again on a signed-in device allows sensitive actions there for a short while.
    /// A wrong PIN counts toward a lockout exactly as at sign-in.
    /// </summary>
    public async Task<SignInResult> StepUp(Guid sessionId, string pin)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var session = await db.StaffSessions.SingleAsync(s => s.Id == sessionId);
        var phone = await db.StaffMembers
            .Where(m => m.Id == session.StaffMemberId)
            .Select(m => m.Phone)
            .SingleAsync();
        var member = (await LockAccount(phone))!;
        var now = clock.GetUtcNow();

        var check = member.CheckPin(pin, now);
        if (check is PinCheck.Right)
        {
            session.StepUpUntil = now + StaffSession.StepUpTime;
        }

        await Commit(transaction);

        return check switch
        {
            PinCheck.Right => new SignInResult.SteppedUp(),
            PinCheck.LockedOut locked => new SignInResult.LockedOut(locked.Until),
            _ => new SignInResult.WrongPin(),
        };
    }

    private async Task<StaffMember?> LockAccount(string phone)
    {
        var normalized = PhoneNumber.Normalize(phone);
        if (!await db.ScopeToRestaurantOfStaff(normalized))
        {
            return null;
        }

        var rows = await db.StaffMembers
            .FromSql($"""SELECT * FROM "StaffMembers" WHERE "Phone" = {normalized} FOR UPDATE""")
            .ToListAsync();

        return rows.SingleOrDefault();
    }

    private async Task<SignInResult> StartSession(StaffMember member, IDbContextTransaction transaction)
    {
        var (session, token) = StaffSession.Start(member, clock.GetUtcNow());
        db.StaffSessions.Add(session);

        await Commit(transaction);

        return new SignInResult.SignedIn(token);
    }

    private async Task Commit(IDbContextTransaction transaction)
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
