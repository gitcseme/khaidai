using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class ManagerActionsOnOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SetAsideAt",
                table: "Payments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClearReason",
                table: "Orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClearedAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClearedByName",
                table: "Orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClearedByStaffId",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DiscountAmountPoisha",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DiscountPercent",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountReason",
                table: "Orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountedByName",
                table: "Orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DiscountedByStaffId",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MovedAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReopenReason",
                table: "Orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReopenedAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReopenedByName",
                table: "Orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReopenedByStaffId",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RemoveReason",
                table: "JoinedPhones",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RemovedAt",
                table: "JoinedPhones",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RemovedByName",
                table: "JoinedPhones",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RemovedByStaffId",
                table: "JoinedPhones",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SetAsideAt",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ClearReason",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ClearedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ClearedByName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ClearedByStaffId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DiscountAmountPoisha",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DiscountPercent",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DiscountReason",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DiscountedByName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DiscountedByStaffId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "MovedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReopenReason",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReopenedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReopenedByName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReopenedByStaffId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "RemoveReason",
                table: "JoinedPhones");

            migrationBuilder.DropColumn(
                name: "RemovedAt",
                table: "JoinedPhones");

            migrationBuilder.DropColumn(
                name: "RemovedByName",
                table: "JoinedPhones");

            migrationBuilder.DropColumn(
                name: "RemovedByStaffId",
                table: "JoinedPhones");
        }
    }
}
