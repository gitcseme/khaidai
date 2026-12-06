using Khaidai.Core.Data;
using Khaidai.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Khaidai.Api.Tests.Harness;

/// <summary>
/// What the database and the EF model say about tenant isolation (ADR 0002). The one sanctioned database read
/// in the tests: it checks the schema, never a test's data, and it reads as the database owner, whom row-level
/// security doesn't narrow.
/// </summary>
public sealed class Schema(IServiceProvider services, string ownerConnectionString)
{
    /// <summary>The tables of every entity the model says belongs to one Restaurant.</summary>
    public IReadOnlySet<string> RestaurantOwnedTables() =>
        EntityTypes()
            .Where(t => typeof(IRestaurantOwned).IsAssignableFrom(t.ClrType))
            .Select(t => t.GetTableName()!)
            .ToHashSet();

    /// <summary>The tables of every entity that has an EF Core query filter.</summary>
    public IReadOnlySet<string> TablesWithAQueryFilter() =>
        EntityTypes()
            .Where(t => t.GetDeclaredQueryFilters().Count > 0)
            .Select(t => t.GetTableName()!)
            .ToHashSet();

    /// <summary>The tables where row-level security is on and the Restaurant isolation policy applies.</summary>
    public Task<IReadOnlySet<string>> TablesWithRestaurantIsolation() => Tables(
        """
        SELECT p.tablename
        FROM pg_policies AS p
        JOIN pg_class AS c ON c.relname = p.tablename
        JOIN pg_namespace AS n ON n.oid = c.relnamespace AND n.nspname = p.schemaname
        WHERE p.schemaname = 'public' AND p.policyname = @policy AND c.relrowsecurity
        """);

    /// <summary>The tables with a RestaurantId column.</summary>
    public Task<IReadOnlySet<string>> TablesWithARestaurantIdColumn() => Tables(
        """
        SELECT table_name FROM information_schema.columns
        WHERE table_schema = 'public' AND column_name = 'RestaurantId'
        """);

    private List<IEntityType> EntityTypes()
    {
        using var scope = services.CreateScope();

        return scope.ServiceProvider.GetRequiredService<KhaidaiDb>().Model.GetEntityTypes().ToList();
    }

    private async Task<IReadOnlySet<string>> Tables(string sql)
    {
        await using var connection = new NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        if (sql.Contains("@policy", StringComparison.Ordinal))
        {
            command.Parameters.AddWithValue("policy", RestaurantIsolation.PolicyName);
        }

        var tables = new HashSet<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }
}
