using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class Plans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Plans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(22)", maxLength: 22, nullable: false),
                    Code = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Plans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Plans_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlanPeople",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceToken = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    JoinedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Picks = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanPeople", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanPeople_Plans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "Plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PlanPeople_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlanPeople_PlanId_DeviceToken",
                table: "PlanPeople",
                columns: new[] { "PlanId", "DeviceToken" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlanPeople_RestaurantId",
                table: "PlanPeople",
                column: "RestaurantId");

            migrationBuilder.CreateIndex(
                name: "IX_Plans_ChangedAt",
                table: "Plans",
                column: "ChangedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Plans_Key",
                table: "Plans",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Plans_RestaurantId_Code",
                table: "Plans",
                columns: new[] { "RestaurantId", "Code" },
                unique: true);

            migrationBuilder.IsolateRestaurantRows("Plans");
            migrationBuilder.IsolateRestaurantRows("PlanPeople");

            // A Plan's link says which Restaurant it is for only through its key; the deletion job finds the
            // Restaurants with Plans to delete. Both see across Restaurants and tell nothing else.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_restaurant_of_plan(plan_key text) RETURNS uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$ SELECT "RestaurantId" FROM "Plans" WHERE "Key" = plan_key $$;

                CREATE FUNCTION khaidai_restaurants_with_plans_changed_before(cutoff timestamptz) RETURNS SETOF uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$ SELECT DISTINCT "RestaurantId" FROM "Plans" WHERE "ChangedAt" <= cutoff $$;

                REVOKE EXECUTE ON FUNCTION
                    khaidai_restaurant_of_plan(text),
                    khaidai_restaurants_with_plans_changed_before(timestamptz)
                FROM PUBLIC;

                GRANT EXECUTE ON FUNCTION
                    khaidai_restaurant_of_plan(text),
                    khaidai_restaurants_with_plans_changed_before(timestamptz)
                TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION khaidai_restaurants_with_plans_changed_before(timestamptz);
                DROP FUNCTION khaidai_restaurant_of_plan(text);
                """);

            migrationBuilder.DropTable(
                name: "PlanPeople");

            migrationBuilder.DropTable(
                name: "Plans");
        }
    }
}
