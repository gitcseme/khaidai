using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class MenuAvailability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "BusinessDayCutoff",
                table: "Restaurants",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(4, 0, 0)); // existing Restaurants get the default business-day cut-off

            migrationBuilder.AddColumn<bool>(
                name: "Recommended",
                table: "MenuItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SoldOutUntil",
                table: "MenuItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SpiceLevel",
                table: "MenuItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Tags",
                table: "MenuItems",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "ServingFrom",
                table: "Categories",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "ServingUntil",
                table: "Categories",
                type: "time without time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BusinessDayCutoff",
                table: "Restaurants");

            migrationBuilder.DropColumn(
                name: "Recommended",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "SoldOutUntil",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "SpiceLevel",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "Tags",
                table: "MenuItems");

            migrationBuilder.DropColumn(
                name: "ServingFrom",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "ServingUntil",
                table: "Categories");
        }
    }
}
