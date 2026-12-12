using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class Popular : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PopularRank",
                table: "MenuItems",
                type: "integer",
                nullable: true);

            // The finder works across Restaurants, unscoped, so it reads each one's top Popular Menu Item through the
            // first: the best-placed one Guests see now ("not Hidden", as OrderableMenu.ShownIn says). The hourly job
            // finds the Restaurants with Popular to work out through the second: paid Orders in its window, or
            // Popular Menu Items that may stop being Popular. Both see across Restaurants and tell nothing else.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_top_popular_menu_items(restaurant_ids uuid[])
                RETURNS TABLE ("RestaurantId" uuid, "NameEn" text, "NameBn" text)
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$
                    SELECT DISTINCT ON (m."RestaurantId") m."RestaurantId", m."NameEn", m."NameBn"
                    FROM "MenuItems" m
                    WHERE m."RestaurantId" = ANY (restaurant_ids) AND m."PopularRank" IS NOT NULL AND NOT m."Hidden"
                    ORDER BY m."RestaurantId", m."PopularRank"
                $$;

                CREATE FUNCTION khaidai_restaurants_with_popular_to_rank(since timestamptz) RETURNS SETOF uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$
                    SELECT "RestaurantId" FROM "Orders" WHERE "PaidAt" >= since
                    UNION
                    SELECT "RestaurantId" FROM "MenuItems" WHERE "PopularRank" IS NOT NULL
                $$;

                REVOKE EXECUTE ON FUNCTION
                    khaidai_top_popular_menu_items(uuid[]),
                    khaidai_restaurants_with_popular_to_rank(timestamptz)
                FROM PUBLIC;

                GRANT EXECUTE ON FUNCTION
                    khaidai_top_popular_menu_items(uuid[]),
                    khaidai_restaurants_with_popular_to_rank(timestamptz)
                TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION khaidai_restaurants_with_popular_to_rank(timestamptz);
                DROP FUNCTION khaidai_top_popular_menu_items(uuid[]);
                """);

            migrationBuilder.DropColumn(
                name: "PopularRank",
                table: "MenuItems");
        }
    }
}
