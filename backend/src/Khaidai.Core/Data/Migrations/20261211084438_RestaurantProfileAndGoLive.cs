using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class RestaurantProfileAndGoLive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "Restaurants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AreaId",
                table: "Restaurants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CoverId",
                table: "Restaurants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LiveSince",
                table: "Restaurants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LogoId",
                table: "Restaurants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OfflineSince",
                table: "Restaurants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OpeningHours",
                table: "Restaurants",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "Restaurants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Areas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CityEn = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CityBn = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    NameBn = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Areas", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Restaurants_AreaId",
                table: "Restaurants",
                column: "AreaId");

            migrationBuilder.CreateIndex(
                name: "IX_Areas_CityEn_NameEn",
                table: "Areas",
                columns: new[] { "CityEn", "NameEn" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Restaurants_Areas_AreaId",
                table: "Restaurants",
                column: "AreaId",
                principalTable: "Areas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Restaurants made before Go live existed already took Guests: they stay open. New ones start closed.
            migrationBuilder.Sql("""UPDATE "Restaurants" SET "LiveSince" = now();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Restaurants_Areas_AreaId",
                table: "Restaurants");

            migrationBuilder.DropTable(
                name: "Areas");

            migrationBuilder.DropIndex(
                name: "IX_Restaurants_AreaId",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "AreaId",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "CoverId",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "LiveSince",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "LogoId",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "OfflineSince",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "OpeningHours",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "Restaurants");
        }
    }
}
