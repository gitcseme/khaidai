using Microsoft.EntityFrameworkCore.Migrations;

namespace Khaidai.Core.Data;

/// <summary>
/// Row-level security for a Restaurant-owned table (ADR 0002): the app's role sees and writes only the rows of
/// the Restaurant its connection works for. Every migration that adds an <see cref="Tenancy.IRestaurantOwned"/>
/// table calls <see cref="IsolateRestaurantRows"/> for it; a schema test checks none is missed.
/// </summary>
public static class RestaurantIsolation
{
    /// <summary>The policy's name on every Restaurant-owned table, as the TenantIsolation migration named it.</summary>
    public const string PolicyName = "restaurant_isolation";

    /// <summary>Turns on row-level security for <paramref name="table"/>, narrowed to the connection's Restaurant.</summary>
    public static void IsolateRestaurantRows(this MigrationBuilder migration, string table) =>
        migration.Sql($"""
            ALTER TABLE "{table}" ENABLE ROW LEVEL SECURITY;

            CREATE POLICY {PolicyName} ON "{table}" TO {RestaurantScopeInterceptor.AppRole}
            USING ("RestaurantId" = khaidai_current_restaurant())
            WITH CHECK ("RestaurantId" = khaidai_current_restaurant());
            """);

    /// <summary>Undoes <see cref="IsolateRestaurantRows"/>.</summary>
    public static void DropRestaurantIsolation(this MigrationBuilder migration, string table) =>
        migration.Sql($"""
            DROP POLICY {PolicyName} ON "{table}";
            ALTER TABLE "{table}" DISABLE ROW LEVEL SECURITY;
            """);
}
