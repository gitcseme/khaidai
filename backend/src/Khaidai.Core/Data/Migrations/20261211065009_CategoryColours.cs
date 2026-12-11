using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class CategoryColours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Colour",
                table: "Categories",
                type: "character varying(7)",
                maxLength: 7,
                nullable: false,
                defaultValue: "");

            // Categories made before they had colours get them in turn, by their order within each Restaurant, as
            // new ones do (Menu.CategoryColours).
            var palette = string.Join(", ", Menu.CategoryColours.All.Select(c => $"'{c}'"));
            migrationBuilder.Sql($"""
                UPDATE "Categories" AS c
                SET "Colour" = (ARRAY[{palette}])[(numbered.n % {Menu.CategoryColours.All.Count}) + 1]
                FROM (
                    SELECT "Id", ROW_NUMBER() OVER (PARTITION BY "RestaurantId" ORDER BY "Position", "Id") - 1 AS n
                    FROM "Categories"
                ) AS numbered
                WHERE c."Id" = numbered."Id";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Colour",
                table: "Categories");
        }
    }
}
