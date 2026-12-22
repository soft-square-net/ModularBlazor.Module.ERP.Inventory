using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class CustomerReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DeliveredValue",
                table: "sales_order_lines",
                type: "DECIMAL(19,4)",
                precision: 19,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "CustomerReturn",
                table: "erp_inventory_stock_documents",
                type: "BOOLEAN",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeliveredValue",
                table: "sales_order_lines");

            migrationBuilder.DropColumn(
                name: "CustomerReturn",
                table: "erp_inventory_stock_documents");
        }
    }
}
