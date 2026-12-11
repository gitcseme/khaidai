using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class MenuPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxPhotosPerMenuItem",
                table: "Restaurants",
                type: "integer",
                nullable: false,
                defaultValue: Tenancy.MediaLimits.DefaultMaxPhotosPerMenuItem);

            migrationBuilder.CreateTable(
                name: "MenuItemPhotos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    OriginalKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SizesMadeAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuItemPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuItemPhotos_MenuItems_MenuItemId",
                        column: x => x.MenuItemId,
                        principalTable: "MenuItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MenuItemPhotos_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemPhotos_MenuItemId_Position",
                table: "MenuItemPhotos",
                columns: new[] { "MenuItemId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemPhotos_RestaurantId",
                table: "MenuItemPhotos",
                column: "RestaurantId",
                filter: "\"SizesMadeAt\" IS NULL");

            migrationBuilder.IsolateRestaurantRows("MenuItemPhotos");

            // The worker makes photo sizes Restaurant by Restaurant, each in a unit of work scoped to that Restaurant.
            // Unscoped, row-level security shows it no photo, so this function finds the Restaurants with photos still
            // waiting for their sizes, like the lookups in TenantIsolation, and tells nothing else.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_restaurants_with_unready_menu_photos() RETURNS SETOF uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$ SELECT DISTINCT "RestaurantId" FROM "MenuItemPhotos" WHERE "SizesMadeAt" IS NULL $$;

                REVOKE EXECUTE ON FUNCTION khaidai_restaurants_with_unready_menu_photos() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION khaidai_restaurants_with_unready_menu_photos() TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION khaidai_restaurants_with_unready_menu_photos();");

            migrationBuilder.DropTable(
                name: "MenuItemPhotos");

            migrationBuilder.DropColumn(
                name: "MaxPhotosPerMenuItem",
                table: "Restaurants");
        }
    }
}
