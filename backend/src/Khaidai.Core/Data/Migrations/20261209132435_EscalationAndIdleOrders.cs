using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class EscalationAndIdleOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EscalatedAt",
                table: "Rounds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "EscalationTime",
                table: "Restaurants",
                type: "interval",
                nullable: false,
                defaultValue: TimeSpan.FromMinutes(3));

            migrationBuilder.AddColumn<TimeSpan>(
                name: "IdleLimit",
                table: "Restaurants",
                type: "interval",
                nullable: false,
                defaultValue: TimeSpan.FromHours(3));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FlaggedIdleAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            // The worker's jobs raise late Rounds and Idle Orders Restaurant by Restaurant, each in a unit of work
            // scoped to that Restaurant. Unscoped, row-level security shows them no Order, so this function finds the
            // Restaurants with an open Order, like the lookups in TenantIsolation, and tells nothing else.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_restaurants_with_open_orders() RETURNS SETOF uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$ SELECT DISTINCT "RestaurantId" FROM "Orders" WHERE "ClosedAt" IS NULL $$;

                REVOKE EXECUTE ON FUNCTION khaidai_restaurants_with_open_orders() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION khaidai_restaurants_with_open_orders() TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION khaidai_restaurants_with_open_orders();");

            migrationBuilder.DropColumn(
                name: "EscalatedAt",
                table: "Rounds");

            migrationBuilder.DropColumn(
                name: "EscalationTime",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "IdleLimit",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "FlaggedIdleAt",
                table: "Orders");
        }
    }
}
