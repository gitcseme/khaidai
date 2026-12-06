using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Admin;

public abstract record AdminSignInResult
{
    /// <summary>Signed in: <paramref name="Token"/> goes to the device in a cookie.</summary>
    public sealed record SignedIn(string Token) : AdminSignInResult;

    public sealed record Wrong : AdminSignInResult;

    public sealed record LockedOut(DateTimeOffset Until) : AdminSignInResult;
}

/// <summary>
/// The Khaidai Admin's way in to the back office. Each attempt locks the account's row while it is
/// checked, so attempts on one account are counted one after another, however many arrive at once.
/// </summary>
public sealed class AdminSignIn(KhaidaiDb db, TimeProvider clock)
{
    public async Task<AdminSignInResult> SignIn(string email, string password, string code)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var normalized = KhaidaiAdmin.NormalizeEmail(email);
        var admin = (await db.KhaidaiAdmins
                .FromSql($"""SELECT * FROM "KhaidaiAdmins" WHERE "Email" = {normalized} FOR UPDATE""")
                .ToListAsync())
            .SingleOrDefault();

        if (admin is null)
        {
            KhaidaiAdmin.CheckNobody(password);

            return new AdminSignInResult.Wrong();
        }

        var now = clock.GetUtcNow();
        var check = admin.Check(password, code, now);

        AdminSignInResult result = new AdminSignInResult.Wrong();
        if (check is AdminCheck.Right)
        {
            var (session, token) = AdminSession.Start(admin.Id, now);
            db.AdminSessions.Add(session);
            result = new AdminSignInResult.SignedIn(token);
        }
        else if (check is AdminCheck.LockedOut locked)
        {
            result = new AdminSignInResult.LockedOut(locked.Until);
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return result;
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
