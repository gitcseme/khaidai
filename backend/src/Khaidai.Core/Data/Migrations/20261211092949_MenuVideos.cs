using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class MenuVideos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "VideoAllowed",
                table: "Restaurants",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "MenuItemVideos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Seconds = table.Column<double>(type: "double precision", nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SizesMadeAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SmallWidth = table.Column<int>(type: "integer", nullable: false),
                    SmallHeight = table.Column<int>(type: "integer", nullable: false),
                    SmallBytes = table.Column<long>(type: "bigint", nullable: false),
                    LargeWidth = table.Column<int>(type: "integer", nullable: false),
                    LargeHeight = table.Column<int>(type: "integer", nullable: false),
                    LargeBytes = table.Column<long>(type: "bigint", nullable: false),
                    PosterAtMs = table.Column<int>(type: "integer", nullable: false),
                    PosterMadeAtMs = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuItemVideos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuItemVideos_MenuItems_MenuItemId",
                        column: x => x.MenuItemId,
                        principalTable: "MenuItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MenuItemVideos_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemVideos_MenuItemId",
                table: "MenuItemVideos",
                column: "MenuItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemVideos_RestaurantId",
                table: "MenuItemVideos",
                column: "RestaurantId",
                filter: "\"SizesMadeAt\" IS NULL OR \"PosterMadeAtMs\" IS DISTINCT FROM \"PosterAtMs\"");

            migrationBuilder.IsolateRestaurantRows("MenuItemVideos");

            // The worker makes videos Restaurant by Restaurant, each in a unit of work scoped to that Restaurant.
            // Unscoped, row-level security shows it no video, so this function finds the Restaurants with videos
            // whose sizes or poster are still to make, like the one for photos, and tells nothing else.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_restaurants_with_unready_menu_videos() RETURNS SETOF uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$
                    SELECT DISTINCT "RestaurantId" FROM "MenuItemVideos"
                    WHERE "SizesMadeAt" IS NULL OR "PosterMadeAtMs" IS DISTINCT FROM "PosterAtMs"
                $$;

                REVOKE EXECUTE ON FUNCTION khaidai_restaurants_with_unready_menu_videos() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION khaidai_restaurants_with_unready_menu_videos() TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION khaidai_restaurants_with_unready_menu_videos();");

            migrationBuilder.DropTable(
                name: "MenuItemVideos");

            migrationBuilder.DropColumn(
                name: "VideoAllowed",
                table: "Restaurants");
        }
    }
}
