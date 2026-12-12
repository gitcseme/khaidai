using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class RestaurantFinder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<bool>(
                name: "ListedInFinder",
                table: "Restaurants",
                type: "boolean",
                nullable: false,
                defaultValue: true); // Every Restaurant is listed until its Manager says otherwise.

            migrationBuilder.CreateIndex(
                name: "IX_Restaurants_NameBn",
                table: "Restaurants",
                column: "NameBn")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_Restaurants_NameEn",
                table: "Restaurants",
                column: "NameEn")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Restaurants_NameBn",
                table: "Restaurants");

            migrationBuilder.DropIndex(
                name: "IX_Restaurants_NameEn",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "ListedInFinder",
                table: "Restaurants");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}
