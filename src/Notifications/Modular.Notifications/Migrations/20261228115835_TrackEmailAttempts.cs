using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Modular.Notifications.Migrations
{
    /// <inheritdoc />
    public partial class TrackEmailAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Error",
                schema: "Notifications",
                table: "InboxMessages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FailedAttempts",
                schema: "Notifications",
                table: "InboxMessages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                schema: "Notifications",
                table: "InboxMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InboxMessages_ReceivedAt",
                schema: "Notifications",
                table: "InboxMessages",
                column: "ReceivedAt",
                filter: "\"ProcessedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InboxMessages_ReceivedAt",
                schema: "Notifications",
                table: "InboxMessages");

            migrationBuilder.DropColumn(
                name: "Error",
                schema: "Notifications",
                table: "InboxMessages");

            migrationBuilder.DropColumn(
                name: "FailedAttempts",
                schema: "Notifications",
                table: "InboxMessages");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                schema: "Notifications",
                table: "InboxMessages");
        }
    }
}
