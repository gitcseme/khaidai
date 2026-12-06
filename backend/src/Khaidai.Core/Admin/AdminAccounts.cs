using Khaidai.Core.Data;
using Khaidai.Core.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Admin;

/// <summary>What a setup link shows: whose account it sets up, and the QR code for the authenticator app.</summary>
public sealed record AdminSetup(string Email, string TotpUri);

/// <summary>
/// Khaidai Admins add each other; each new Khaidai Admin sets up their own password and authenticator.
/// </summary>
public sealed class AdminAccounts(KhaidaiDb db, TimeProvider clock)
{
    /// <summary>The link is unknown, already used or too old.</summary>
    private static readonly Refusal NoSuchLink = Refusal.NotFound(
        "This setup link has been used or has run out. Ask another Khaidai Admin for a new one.");

    /// <summary>Adds a Khaidai Admin; the setup link carries the token it answers, for the new one only.</summary>
    public async Task<Outcome<string>> Add(string email)
    {
        if (!KhaidaiAdmin.IsWellFormedEmail(email.Trim()))
        {
            return Refusal.Invalid("That isn't an email address.");
        }

        var (admin, setupToken) = KhaidaiAdmin.AddWithSetupLink(email, clock.GetUtcNow());
        db.KhaidaiAdmins.Add(admin);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.UniqueViolation() is not null)
        {
            return Refusal.Conflict("A Khaidai Admin with that email already exists.");
        }

        return setupToken;
    }

    public async Task<Outcome<AdminSetup>> OpenSetup(string setupToken) =>
        await FindWaitingForSetup(setupToken) is { } admin
            ? new AdminSetup(admin.Email, Totp.SetupUri(admin.Email, admin.TotpSecret))
            : NoSuchLink;

    /// <summary>
    /// Locks the new Khaidai Admin's row while the link is used, so a link submitted twice at once is used once.
    /// Setting up signs the new Khaidai Admin in.
    /// </summary>
    public async Task<Outcome<SessionStarted>> FinishSetup(string setupToken, string password, string code)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var admin = await LockWaitingForSetup(setupToken);
        var now = clock.GetUtcNow();

        if (admin is null)
        {
            return NoSuchLink;
        }

        if (password.Length < KhaidaiAdmin.MinimumPasswordLength)
        {
            return Refusal.Invalid($"A password has at least {KhaidaiAdmin.MinimumPasswordLength} characters.");
        }

        if (!admin.FinishSetup(password, code, now))
        {
            return Refusal.Invalid(
                "That code doesn't match. Check the authenticator app and try the newest code.");
        }

        var (session, started) = AdminSession.Start(admin.Id, now);
        db.AdminSessions.Add(session);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return started;
    }

    private async Task<KhaidaiAdmin?> FindWaitingForSetup(string setupToken)
    {
        var tokenHash = SessionToken.HashOf(setupToken);
        var admin = await db.KhaidaiAdmins.SingleOrDefaultAsync(a => a.SetupTokenHash == tokenHash);

        return WaitingForSetup(admin);
    }

    private async Task<KhaidaiAdmin?> LockWaitingForSetup(string setupToken)
    {
        var tokenHash = SessionToken.HashOf(setupToken);
        var admin = await db.KhaidaiAdmins.LockSingleOrDefault(a => a.SetupTokenHash, tokenHash);

        return WaitingForSetup(admin);
    }

    private KhaidaiAdmin? WaitingForSetup(KhaidaiAdmin? admin) =>
        admin is not null && admin.IsWaitingForSetup(clock.GetUtcNow()) ? admin : null;
}
