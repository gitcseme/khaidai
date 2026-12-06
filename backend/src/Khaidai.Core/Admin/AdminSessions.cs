using Khaidai.Core.Data;
using Khaidai.Core.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Khaidai.Core.Admin;

public sealed record SignedInAdmin(Guid SessionId, Guid KhaidaiAdminId, string Email);

/// <summary>Finds the Khaidai Admin session behind a device's token.</summary>
public sealed class AdminSessions(KhaidaiDb db, IDbContextFactory<KhaidaiDb> units, TimeProvider clock)
{
    /// <summary>Who is signed in with this token; null if nobody is. It works in a unit of work of its own.</summary>
    public async Task<SignedInAdmin?> Resume(string token)
    {
        await using var unit = await units.CreateDbContextAsync();

        return await (
                from session in unit.AdminSessions.Live(token, clock.GetUtcNow())
                join admin in unit.KhaidaiAdmins on session.KhaidaiAdminId equals admin.Id
                select new SignedInAdmin(session.Id, admin.Id, admin.Email))
            .SingleOrDefaultAsync();
    }

    public Task End(Guid sessionId) =>
        db.AdminSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync();
}
