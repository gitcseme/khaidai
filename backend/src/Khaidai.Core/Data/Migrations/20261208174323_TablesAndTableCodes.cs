using System;
using Khaidai.Core.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class TablesAndTableCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tables_RestaurantId",
                table: "Tables");

            migrationBuilder.AlterColumn<string>(
                name: "Label",
                table: "Tables",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "Tables",
                type: "character varying(4)",
                maxLength: 4,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "Tables",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VisitId",
                table: "Tables",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Tables already set up get a Table Code and a visit of their own.
            migrationBuilder.Sql("""
                UPDATE "Tables"
                SET "Code" = lpad(floor(random() * 10000)::int::text, 4, '0'),
                    "VisitId" = gen_random_uuid();
                """);

            migrationBuilder.CreateTable(
                name: "JoinedPhones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TableId = table.Column<Guid>(type: "uuid", nullable: false),
                    VisitId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceToken = table.Column<string>(type: "text", nullable: false),
                    JoinedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JoinedPhones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JoinedPhones_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_JoinedPhones_Tables_TableId",
                        column: x => x.TableId,
                        principalTable: "Tables",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TableCodeGuesses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RestaurantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceToken = table.Column<string>(type: "text", nullable: false),
                    LockedUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    WrongTries = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TableCodeGuesses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TableCodeGuesses_Restaurants_RestaurantId",
                        column: x => x.RestaurantId,
                        principalTable: "Restaurants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tables_RestaurantId_Label",
                table: "Tables",
                columns: new[] { "RestaurantId", "Label" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_JoinedPhones_RestaurantId",
                table: "JoinedPhones",
                column: "RestaurantId");

            migrationBuilder.CreateIndex(
                name: "IX_JoinedPhones_TableId_VisitId_DeviceToken",
                table: "JoinedPhones",
                columns: new[] { "TableId", "VisitId", "DeviceToken" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TableCodeGuesses_RestaurantId_DeviceToken",
                table: "TableCodeGuesses",
                columns: new[] { "RestaurantId", "DeviceToken" },
                unique: true);

            migrationBuilder.IsolateRestaurantRows("JoinedPhones");
            migrationBuilder.IsolateRestaurantRows("TableCodeGuesses");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JoinedPhones");

            migrationBuilder.DropTable(
                name: "TableCodeGuesses");

            migrationBuilder.DropIndex(
                name: "IX_Tables_RestaurantId_Label",
                table: "Tables");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "Tables");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Tables");

            migrationBuilder.DropColumn(
                name: "VisitId",
                table: "Tables");

            migrationBuilder.AlterColumn<string>(
                name: "Label",
                table: "Tables",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30);

            migrationBuilder.CreateIndex(
                name: "IX_Tables_RestaurantId",
                table: "Tables",
                column: "RestaurantId");
        }
    }
}
