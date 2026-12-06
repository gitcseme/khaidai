using Khaidai.Core.Data;
using Khaidai.Core.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Khaidai.Core.Staff;

/// <summary>
/// Every check of a Staff PIN: signing in, choosing one and stepping up. Each locks the account's row
/// for its duration, so attempts on one account are counted one after another, however many arrive at once.
/// A sign-in that is done starts a session, whose token goes to the device in a cookie.
/// </summary>
public sealed class StaffSignIn(KhaidaiDb db, TimeProvider clock)
{
    private static readonly Refusal WrongPhoneOrPin = Refusal.WrongCredentials("Wrong phone number or PIN.");

    /// <summary>A wrong PIN at step-up, where the phone number is already known.</summary>
    private static readonly Refusal WrongPin = Refusal.NotAllowed("Wrong PIN.");

    /// <summary>No PIN can be chosen for this phone number: unknown, already chosen, or too late.</summary>
    private static readonly Refusal CantChoosePin =
        Refusal.NotAllowed("This account can't choose a PIN. Ask your Manager to clear it.");

    private static readonly Refusal MalformedPin = Refusal.Invalid("A PIN is exactly 4 digits.");

    public async Task<Outcome<SessionStarted>> SignIn(string phone, string pin)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var member = await LockAccount(phone);

        if (member is not { IsActive: true })
        {
            Pin.Matches(pin, null); // takes as long as a real check, so timing doesn't reveal phone numbers

            return WrongPhoneOrPin;
        }

        var check = member.CheckPin(pin, clock.GetUtcNow());
        if (check is PinCheck.Right)
        {
            return await StartSession(member, transaction);
        }

        await Commit(transaction);

        return check is PinCheck.LockedOut locked ? LockedOut(locked.Until) : WrongPhoneOrPin;
    }

    /// <summary>Claims a new or cleared account by choosing its PIN, which also signs in.</summary>
    public async Task<Outcome<SessionStarted>> ChoosePin(string phone, string pin)
    {
        if (!Pin.IsWellFormed(pin))
        {
            return MalformedPin;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var member = await LockAccount(phone);
        var now = clock.GetUtcNow();

        if (member is null || !member.CanChoosePin(now))
        {
            return CantChoosePin;
        }

        member.ChoosePin(pin, now);

        return await StartSession(member, transaction);
    }

    /// <summary>
    /// Entering the PIN again on a signed-in device allows sensitive actions there for a short while, until the
    /// time it answers with. A wrong PIN counts toward a lockout exactly as at sign-in.
    /// </summary>
    public async Task<Outcome<DateTimeOffset>> StepUp(Guid sessionId, string pin)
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
            PinCheck.Right => session.StepUpUntil!.Value,
            PinCheck.LockedOut locked => LockedOut(locked.Until),
            _ => WrongPin,
        };
    }

    /// <summary>Too many wrong PINs: locked until <paramref name="until"/>, or until the PIN is cleared.</summary>
    private static Refusal LockedOut(DateTimeOffset? until) => until is not null
        ? Refusal.LockedOut("Too many wrong PINs. Try again in a few minutes.", until)
        : Refusal.LockedOut("Too many wrong PINs. Ask your Manager to clear your PIN.", null);

    private async Task<StaffMember?> LockAccount(string phone)
    {
        var normalized = PhoneNumber.Normalize(phone);
        if (!await db.ScopeToRestaurantOfStaff(normalized))
        {
            return null;
        }

        return await db.StaffMembers.LockSingleOrDefault(m => m.Phone, normalized);
    }

    private async Task<SessionStarted> StartSession(StaffMember member, IDbContextTransaction transaction)
    {
        var (session, started) = StaffSession.Start(member, clock.GetUtcNow());
        db.StaffSessions.Add(session);

        await Commit(transaction);

        return started;
    }

    private async Task Commit(IDbContextTransaction transaction)
    {
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
