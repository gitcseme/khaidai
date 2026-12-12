using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlanChoosing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlanCodeGuesses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceToken = table.Column<string>(type: "text", nullable: false),
                    LockedUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    WrongTries = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanCodeGuesses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanCodeGuesses_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlanOpenings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceToken = table.Column<string>(type: "text", nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanOpenings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanOpenings_Plans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "Plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PlanOpenings_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlanCodeGuesses_RestaurantId_DeviceToken",
                table: "PlanCodeGuesses",
                columns: new[] { "RestaurantId", "DeviceToken" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlanOpenings_PlanId_DeviceToken",
                table: "PlanOpenings",
                columns: new[] { "PlanId", "DeviceToken" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlanOpenings_RestaurantId_DeviceToken",
                table: "PlanOpenings",
                columns: new[] { "RestaurantId", "DeviceToken" });

            migrationBuilder.IsolateRestaurantRows("PlanCodeGuesses");
            migrationBuilder.IsolateRestaurantRows("PlanOpenings");

            // A Plan Code is unique only within its Restaurant: at another Restaurant's Table, the Guest is told which
            // Restaurant it is for. It sees across Restaurants and tells nothing else.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_restaurants_with_plan_code(plan_code text) RETURNS SETOF uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$ SELECT "RestaurantId" FROM "Plans" WHERE "Code" = plan_code $$;

                REVOKE EXECUTE ON FUNCTION khaidai_restaurants_with_plan_code(text) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION khaidai_restaurants_with_plan_code(text) TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION khaidai_restaurants_with_plan_code(text);");

            migrationBuilder.DropTable(
                name: "PlanCodeGuesses");

            migrationBuilder.DropTable(
                name: "PlanOpenings");
        }
    }
}
