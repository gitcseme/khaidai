using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Admin;

public sealed record SignedInAdmin(Guid SessionId, Guid KhaidaiAdminId, string Email);

/// <summary>Finds the Khaidai Admin session behind a device's token.</summary>
public sealed class AdminSessions(KhaidaiDb db, TimeProvider clock)
{
    public Task<SignedInAdmin?> Resume(string token)
    {
        var tokenHash = SessionToken.HashOf(token);
        var now = clock.GetUtcNow();

        return (
                from session in db.AdminSessions
                join admin in db.KhaidaiAdmins on session.KhaidaiAdminId equals admin.Id
                where session.TokenHash == tokenHash && session.ExpiresAt > now
                select new SignedInAdmin(session.Id, admin.Id, admin.Email))
            .SingleOrDefaultAsync();
    }

    public Task End(Guid sessionId) =>
        db.AdminSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync();
}
