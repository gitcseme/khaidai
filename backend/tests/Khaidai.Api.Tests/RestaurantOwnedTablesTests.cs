using Khaidai.Api.Tests.Harness;

namespace Khaidai.Api.Tests;

/// <summary>
/// Every Restaurant-owned table is isolated twice (ADR 0002): by an EF Core query filter and by Postgres
/// row-level security. A new table that forgets either is a data leak, so these read the schema itself.
/// </summary>
[Collection(nameof(KhaidaiCollection))]
public sealed class RestaurantOwnedTablesTests(KhaidaiApp app)
{
    [Fact]
    public async Task Every_Restaurant_owned_table_has_row_level_security()
    {
        var owned = app.Schema.RestaurantOwnedTables();

        Assert.NotEmpty(owned);
        Assert.Empty(owned.Except(await app.Schema.TablesWithRestaurantIsolation()));
    }

    [Fact]
    public void Every_Restaurant_owned_entity_has_a_query_filter()
    {
        var owned = app.Schema.RestaurantOwnedTables();

        Assert.Empty(owned.Except(app.Schema.TablesWithAQueryFilter()));
    }

    [Fact]
    public async Task Every_table_with_a_RestaurantId_column_is_Restaurant_owned()
    {
        var withColumn = await app.Schema.TablesWithARestaurantIdColumn();

        Assert.Empty(withColumn.Except(app.Schema.RestaurantOwnedTables()));
    }
}
