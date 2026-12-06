using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Khaidai.Core.Data;

public static class UniqueViolations
{
    /// <summary>The Postgres error when saving broke a unique constraint (its name, its table), else null.</summary>
    public static PostgresException? UniqueViolation(this DbUpdateException e) =>
        e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique ? unique : null;
}
