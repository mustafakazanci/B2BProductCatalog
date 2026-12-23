using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Catalog.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddProductListingIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Products_Brand_PriceTry",
                table: "Products",
                columns: new[] { "Brand", "PriceTry" })
                .Annotation("SqlServer:Include", new[] { "Name", "Category" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_Category_PriceTry",
                table: "Products",
                columns: new[] { "Category", "PriceTry" })
                .Annotation("SqlServer:Include", new[] { "Name", "Brand" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_PriceTry",
                table: "Products",
                column: "PriceTry")
                .Annotation("SqlServer:Include", new[] { "Name", "Category", "Brand" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_Brand_PriceTry",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_Category_PriceTry",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_PriceTry",
                table: "Products");
        }
    }
}
