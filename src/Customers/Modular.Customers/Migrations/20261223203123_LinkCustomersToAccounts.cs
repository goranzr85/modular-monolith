using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Modular.Customers.Migrations
{
    /// <inheritdoc />
    public partial class LinkCustomersToAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing customers belong to no account, and unpublished rows would bring their copies back.
            migrationBuilder.Sql("""
                DELETE FROM "Users"."Customers";
                DELETE FROM "Users"."OutboxMessages";
                DROP INDEX "Users"."IX_Customer_Contact_Email";
                DROP INDEX "Users"."IX_Customer_Contact_Phone";
                """);

            migrationBuilder.DropColumn(
                name: "City",
                schema: "Users",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "PrimaryContactType",
                schema: "Users",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "State",
                schema: "Users",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Street",
                schema: "Users",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "Zip",
                schema: "Users",
                table: "Customers");

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                schema: "Users",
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
                schema: "Users",
                table: "Customers",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(254)",
                oldMaxLength: 254);

            migrationBuilder.AddColumn<string>(
                name: "City",
                schema: "Users",
                table: "Customers",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PrimaryContactType",
                schema: "Users",
                table: "Customers",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "State",
                schema: "Users",
                table: "Customers",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Street",
                schema: "Users",
                table: "Customers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Zip",
                schema: "Users",
                table: "Customers",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX "IX_Customer_Contact_Email" ON "Users"."Customers" ("Email") WHERE "Email" IS NOT NULL;
                CREATE UNIQUE INDEX "IX_Customer_Contact_Phone" ON "Users"."Customers" ("Phone") WHERE "Phone" IS NOT NULL;
                """);
        }
    }
}
