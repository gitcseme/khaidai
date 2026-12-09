using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class VoidsAndStaffRounds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "DeviceToken",
                table: "Rounds",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<Guid>(
                name: "SentByStaffId",
                table: "Rounds",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SentByStaffName",
                table: "Rounds",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoidReason",
                table: "RoundLine",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VoidedAt",
                table: "RoundLine",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VoidedById",
                table: "RoundLine",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoidedByName",
                table: "RoundLine",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SentByStaffId",
                table: "Rounds");

            migrationBuilder.DropColumn(
                name: "SentByStaffName",
                table: "Rounds");

            migrationBuilder.DropColumn(
                name: "VoidReason",
                table: "RoundLine");

            migrationBuilder.DropColumn(
                name: "VoidedAt",
                table: "RoundLine");

            migrationBuilder.DropColumn(
                name: "VoidedById",
                table: "RoundLine");

            migrationBuilder.DropColumn(
                name: "VoidedByName",
                table: "RoundLine");

            migrationBuilder.AlterColumn<string>(
                name: "DeviceToken",
                table: "Rounds",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);
        }
    }
}
