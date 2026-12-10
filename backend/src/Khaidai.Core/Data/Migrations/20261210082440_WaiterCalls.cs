using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class WaiterCalls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WaiterCalls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    VisitId = table.Column<Guid>(type: "uuid", nullable: false),
                    JoinedPhoneId = table.Column<Guid>(type: "uuid", nullable: false),
                    GuestName = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CalledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GoingAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    GoingByStaffId = table.Column<Guid>(type: "uuid", nullable: true),
                    GoingByName = table.Column<string>(type: "text", nullable: true),
                    CancelledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EscalatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WaiterCalls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WaiterCalls_JoinedPhones_JoinedPhoneId",
                        column: x => x.JoinedPhoneId,
                        principalTable: "JoinedPhones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WaiterCalls_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WaiterCalls_JoinedPhoneId",
                table: "WaiterCalls",
                column: "JoinedPhoneId");

            migrationBuilder.CreateIndex(
                name: "IX_WaiterCalls_RestaurantId",
                table: "WaiterCalls",
                column: "RestaurantId");

            migrationBuilder.CreateIndex(
                name: "IX_WaiterCalls_VisitId",
                table: "WaiterCalls",
                column: "VisitId",
                unique: true,
                filter: "\"GoingAt\" IS NULL AND \"CancelledAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WaiterCalls_VisitId_CalledAt",
                table: "WaiterCalls",
                columns: new[] { "VisitId", "CalledAt" });

            migrationBuilder.IsolateRestaurantRows("WaiterCalls");

            // The worker raises unanswered Waiter Calls Restaurant by Restaurant, each in a unit of work scoped to that
            // Restaurant. A call may ring before the Table's first Round opens an Order, so this function finds the
            // Restaurants with a call still ringing at a Table's current visit, like
            // khaidai_restaurants_with_open_orders, and tells nothing else.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_restaurants_with_open_waiter_calls() RETURNS SETOF uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$
                    SELECT DISTINCT c."RestaurantId"
                    FROM "WaiterCalls" c JOIN "Tables" t ON t."VisitId" = c."VisitId"
                    WHERE c."GoingAt" IS NULL AND c."CancelledAt" IS NULL AND t."DeletedAt" IS NULL
                $$;

                REVOKE EXECUTE ON FUNCTION khaidai_restaurants_with_open_waiter_calls() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION khaidai_restaurants_with_open_waiter_calls() TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION khaidai_restaurants_with_open_waiter_calls();");

            migrationBuilder.DropTable(
                name: "WaiterCalls");
        }
    }
}
