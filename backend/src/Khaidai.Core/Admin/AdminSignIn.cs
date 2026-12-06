using Khaidai.Core.Data;
using Khaidai.Core.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Admin;

/// <summary>
/// The Khaidai Admin's way in to the back office. Each attempt locks the account's row while it is
/// checked, so attempts on one account are counted one after another, however many arrive at once.
/// </summary>
public sealed class AdminSignIn(KhaidaiDb db, TimeProvider clock)
{
    private static readonly Refusal Wrong = Refusal.WrongCredentials("Wrong email, password or code.");

    /// <summary>Signs in: the session's token goes to the device in a cookie.</summary>
    public async Task<Outcome<SessionStarted>> SignIn(string email, string password, string code)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var normalized = KhaidaiAdmin.NormalizeEmail(email);
        var admin = await db.KhaidaiAdmins.LockSingleOrDefault(a => a.Email, normalized);

        if (admin is null)
        {
            KhaidaiAdmin.CheckNobody(password);

            return Wrong;
        }

        var now = clock.GetUtcNow();
        var check = admin.Check(password, code, now);

        Outcome<SessionStarted> outcome = Wrong;
        if (check is AdminCheck.Right)
        {
            var (session, started) = AdminSession.Start(admin.Id, now);
            db.AdminSessions.Add(session);
            outcome = started;
        }
        else if (check is AdminCheck.LockedOut locked)
        {
            outcome = Refusal.LockedOut(
                $"Too many wrong attempts. Try again in {KhaidaiAdmin.Lockouts.LockoutTime.TotalMinutes:0} minutes.",
                locked.Until);
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return outcome;
    }

    /// <summary>
    /// Adds the first Khaidai Admin from configuration, only while there is no Khaidai Admin at all, so stale
    /// configuration can never bring back a removed Khaidai Admin or reset a password.
    /// </summary>
    public async Task AddFirstAdmin(string email, string password, string totpSecret)
    {
        if (await db.KhaidaiAdmins.AnyAsync())
        {
            return;
        }

        db.KhaidaiAdmins.Add(KhaidaiAdmin.AddFirst(email, password, totpSecret));
        await db.SaveChangesAsync();
    }
}
