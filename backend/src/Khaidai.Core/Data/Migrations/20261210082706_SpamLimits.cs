using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class SpamLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LastRoundsFromPhones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceToken = table.Column<string>(type: "text", nullable: false),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LastRoundsFromPhones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LastRoundsFromPhones_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Each phone's last Round time is a Restaurant-owned row: row-level security keeps each Restaurant's to
            // itself (ADR 0002).
            migrationBuilder.IsolateRestaurantRows("LastRoundsFromPhones");

            migrationBuilder.CreateIndex(
                name: "IX_LastRoundsFromPhones_RestaurantId_DeviceToken_IpAddress",
                table: "LastRoundsFromPhones",
                columns: new[] { "RestaurantId", "DeviceToken", "IpAddress" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LastRoundsFromPhones");
        }
    }
}
