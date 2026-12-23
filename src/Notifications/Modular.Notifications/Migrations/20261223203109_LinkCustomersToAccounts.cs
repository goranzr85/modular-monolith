using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Modular.Notifications.Migrations
{
    /// <inheritdoc />
    public partial class LinkCustomersToAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Copies of customers that belong to no account.
            migrationBuilder.Sql("""DELETE FROM "Notifications"."Customers";""");

            migrationBuilder.DropColumn(
                name: "PrimaryContactType",
                schema: "Notifications",
                table: "Customers");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                schema: "Notifications",
                table: "Customers",
                type: "character varying(254)",
                maxLength: 254,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(80)",
                oldMaxLength: 80,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Email",
                schema: "Notifications",
                table: "Customers",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(254)",
                oldMaxLength: 254);

            migrationBuilder.AddColumn<string>(
                name: "PrimaryContactType",
                schema: "Notifications",
                table: "Customers",
                type: "text",
                nullable: false,
                defaultValue: "");
        }
    }
}
