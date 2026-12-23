using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Modular.Catalog.Migrations
{
    /// <inheritdoc />
    public partial class AddProductVersionAndImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Version",
                schema: "Catalogs",
                table: "Products",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.CreateTable(
                name: "ProductImages",
                schema: "Catalogs",
                columns: table => new
                {
                    Sku = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    Hash = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductImages", x => x.Sku);
                    table.ForeignKey(
                        name: "FK_ProductImages_Products_Sku",
                        column: x => x.Sku,
                        principalSchema: "Catalogs",
                        principalTable: "Products",
                        principalColumn: "Sku",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProductImages",
                schema: "Catalogs");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "Catalogs",
                table: "Products");
        }
    }
}
