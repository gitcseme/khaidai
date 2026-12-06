using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <summary>
    /// The Menu editor: Categories, Menu Item texts in both languages, serves-N, Hidden, the Restaurant's default
    /// language, and the record of every Menu edit.
    /// </summary>
    public partial class MenuEditor : Migration
    {
        private static readonly string[] NewRestaurantOwnedTables = ["Categories", "MenuEdits"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "NameEn",
                table: "RoundLine",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<string>(
                name: "DefaultLanguage",
                table: "Restaurants",
                type: "text",
                nullable: false,
                defaultValue: "En");

            migrationBuilder.AlterColumn<string>(
                name: "NameEn",
                table: "MenuItems",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.CreateTable(
                name: "Categories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    NameBn = table.Column<string>(type: "text", nullable: true),
                    NameEn = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Categories_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddColumn<Guid>(
                name: "CategoryId",
                table: "MenuItems",
                type: "uuid",
                nullable: true);

            // Menu Items from before Categories go into one Category per Restaurant, "Menu".
            migrationBuilder.Sql("""
                INSERT INTO "Categories" ("Id", "RestaurantId", "Position", "NameEn", "NameBn")
                SELECT gen_random_uuid(), r."RestaurantId", 0, 'Menu', 'মেনু'
                FROM (SELECT DISTINCT "RestaurantId" FROM "MenuItems") AS r;

                UPDATE "MenuItems" AS m SET "CategoryId" = c."Id"
                FROM "Categories" AS c WHERE c."RestaurantId" = m."RestaurantId";
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "CategoryId",
                table: "MenuItems",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Hidden",
                table: "MenuItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "IngredientsBn",
                table: "MenuItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IngredientsEn",
                table: "MenuItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LongDescriptionBn",
                table: "MenuItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LongDescriptionEn",
                table: "MenuItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServesMax",
                table: "MenuItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServesMin",
                table: "MenuItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShortDescriptionBn",
                table: "MenuItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShortDescriptionEn",
                table: "MenuItems",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MenuEdits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EditorKind = table.Column<string>(type: "text", nullable: false),
                    EditorId = table.Column<Guid>(type: "uuid", nullable: false),
                    EditorName = table.Column<string>(type: "text", nullable: false),
                    What = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuEdits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuEdits_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItems_CategoryId",
                table: "MenuItems",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_RestaurantId",
                table: "Categories",
                column: "RestaurantId");

            migrationBuilder.CreateIndex(
                name: "IX_MenuEdits_RestaurantId_At",
                table: "MenuEdits",
                columns: new[] { "RestaurantId", "At" });

            migrationBuilder.AddForeignKey(
                name: "FK_MenuItems_Categories_CategoryId",
                table: "MenuItems",
                column: "CategoryId",
                principalTable: "Categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Tenant isolation, as in the TenantIsolation migration (ADR 0002).
            foreach (var table in NewRestaurantOwnedTables)
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE "{table}" ENABLE ROW LEVEL SECURITY;

                    CREATE POLICY restaurant_isolation ON "{table}" TO khaidai_app
                    USING ("RestaurantId" = khaidai_current_restaurant())
                    WITH CHECK ("RestaurantId" = khaidai_current_restaurant());
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A name only in Bangla still needs an English one before the column can be required again.
            migrationBuilder.Sql("""
                UPDATE "MenuItems" SET "NameEn" = COALESCE("NameEn", "NameBn", '') WHERE "NameEn" IS NULL;
                UPDATE "RoundLine" SET "NameEn" = COALESCE("NameEn", "NameBn", '') WHERE "NameEn" IS NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_MenuItems_Categories_CategoryId",
                table: "MenuItems");

            migrationBuilder.DropTable(
                name: "Categories");

            migrationBuilder.DropTable(
                name: "MenuEdits");

            migrationBuilder.DropIndex(
                name: "IX_MenuItems_CategoryId",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "DefaultLanguage",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "Hidden",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "IngredientsBn",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "IngredientsEn",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "LongDescriptionBn",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "LongDescriptionEn",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "ServesMax",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "ServesMin",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "ShortDescriptionBn",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "ShortDescriptionEn",
                table: "MenuItems");

            migrationBuilder.AlterColumn<string>(
                name: "NameEn",
                table: "RoundLine",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "NameEn",
                table: "MenuItems",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);
        }
    }
}
