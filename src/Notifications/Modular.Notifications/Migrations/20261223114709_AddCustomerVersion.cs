using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Modular.Notifications.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Version",
                schema: "Notifications",
                table: "Customers",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                schema: "Notifications",
                table: "Customers");
        }
    }
}
