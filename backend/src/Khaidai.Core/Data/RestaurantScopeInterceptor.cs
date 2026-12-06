using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Khaidai.Core.Data;

/// <summary>
/// The database side of tenant isolation (ADR 0002). Every connection the app opens drops to the
/// <see cref="AppRole"/> role, which row-level security applies to, and says which Restaurant it works for.
/// Row-level security then lets it see and write that Restaurant's rows only: none at all when it works for
/// no Restaurant. Migrations run as the database owner instead, which policies don't apply to.
/// </summary>
public sealed class RestaurantScopeInterceptor : DbConnectionInterceptor
{
    /// <summary>The role the app works as; the migration that adds row-level security creates it.</summary>
    public const string AppRole = "khaidai_app";

    /// <summary>The setting the policies read; see the TenantIsolation migration.</summary>
    public const string RestaurantSetting = "khaidai.restaurant_id";

    private const string SetRestaurantSql = $"SELECT set_config('{RestaurantSetting}', @restaurant, false)";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
        Run(connection, $"SET ROLE {AppRole}; {SetRestaurantSql}", RestaurantOf(eventData)).GetAwaiter().GetResult();

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default) =>
        Run(connection, $"SET ROLE {AppRole}; {SetRestaurantSql}", RestaurantOf(eventData), cancellationToken);

    /// <summary>Tells a connection that is open already, in the app's role, which Restaurant it works for.</summary>
    public static Task SwitchRestaurant(DbConnection connection, Guid restaurantId) =>
        Run(connection, SetRestaurantSql, restaurantId);

    private static async Task Run(
        DbConnection connection,
        string sql,
        Guid? restaurantId,
        CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var parameter = command.CreateParameter();
        parameter.ParameterName = "restaurant";
        parameter.Value = restaurantId?.ToString() ?? "";
        command.Parameters.Add(parameter);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static Guid? RestaurantOf(ConnectionEndEventData eventData) =>
        ((KhaidaiDb)eventData.Context!).ScopedRestaurantId;
}
