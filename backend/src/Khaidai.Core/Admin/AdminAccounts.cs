using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Khaidai.Core.Admin;

public abstract record AddAdminResult
{
    /// <summary>Added: the setup link carries <paramref name="SetupToken"/>, for the new Admin only.</summary>
    public sealed record Added(string SetupToken) : AddAdminResult;

    public sealed record EmailTaken : AddAdminResult;

    public sealed record MalformedEmail : AddAdminResult;
}

/// <summary>What a setup link shows: whose account it sets up, and the QR code for the authenticator app.</summary>
public sealed record AdminSetup(string Email, string TotpUri);

public abstract record FinishSetupResult
{
    public sealed record SignedIn(string Token) : FinishSetupResult;

    /// <summary>The link is unknown, already used or too old.</summary>
    public sealed record NoSuchLink : FinishSetupResult;

    public sealed record PasswordTooShort : FinishSetupResult;

    public sealed record WrongCode : FinishSetupResult;
}

/// <summary>Khaidai Admins add each other; each new Admin sets up their own password and authenticator.</summary>
public sealed class AdminAccounts(KhaidaiDb db, TimeProvider clock)
{
    public async Task<AddAdminResult> Add(string email)
    {
        if (!KhaidaiAdmin.IsWellFormedEmail(email.Trim()))
        {
            return new AddAdminResult.MalformedEmail();
        }

        var (admin, setupToken) = KhaidaiAdmin.AddWithSetupLink(email, clock.GetUtcNow());
        db.KhaidaiAdmins.Add(admin);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
                                          {
                                              SqlState: PostgresErrorCodes.UniqueViolation,
                                          })
        {
            return new AddAdminResult.EmailTaken();
        }

        return new AddAdminResult.Added(setupToken);
    }

    public async Task<AdminSetup?> OpenSetup(string setupToken) =>
        await WaitingForSetup(setupToken) is { } admin
            ? new AdminSetup(admin.Email, Totp.SetupUri(admin.Email, admin.TotpSecret))
            : null;

    public async Task<FinishSetupResult> FinishSetup(string setupToken, string password, string code)
    {
        var admin = await WaitingForSetup(setupToken);
        var now = clock.GetUtcNow();

        if (admin is null)
        {
            return new FinishSetupResult.NoSuchLink();
        }

        if (password.Length < KhaidaiAdmin.MinimumPasswordLength)
        {
            return new FinishSetupResult.PasswordTooShort();
        }

        if (!admin.FinishSetup(password, code, now))
        {
            return new FinishSetupResult.WrongCode();
        }

        var (session, token) = AdminSession.Start(admin.Id, now);
        db.AdminSessions.Add(session);
        await db.SaveChangesAsync();

        return new FinishSetupResult.SignedIn(token);
    }

    private async Task<KhaidaiAdmin?> WaitingForSetup(string setupToken)
    {
        var tokenHash = SessionToken.HashOf(setupToken);
        var admin = await db.KhaidaiAdmins.SingleOrDefaultAsync(a => a.SetupTokenHash == tokenHash);

        return admin is not null && admin.IsWaitingForSetup(clock.GetUtcNow()) ? admin : null;
    }
}
