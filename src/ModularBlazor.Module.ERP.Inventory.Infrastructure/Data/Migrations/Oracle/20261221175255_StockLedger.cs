using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class StockLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LedgerRole",
                table: "erp_inventory_warehouses",
                type: "NVARCHAR2(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "stock");

            migrationBuilder.AddColumn<int>(
                name: "LedgerAttempt",
                table: "erp_inventory_stock_documents",
                type: "NUMBER(10)",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "LedgerCode",
                table: "erp_inventory_stock_documents",
                type: "NVARCHAR2(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LedgerEntry",
                table: "erp_inventory_stock_documents",
                type: "NVARCHAR2(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LedgerReason",
                table: "erp_inventory_stock_documents",
                type: "NVARCHAR2(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LedgerStatus",
                table: "erp_inventory_stock_documents",
                type: "NVARCHAR2(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "None");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LedgerRole",
                table: "erp_inventory_warehouses");

            migrationBuilder.DropColumn(
                name: "LedgerAttempt",
                table: "erp_inventory_stock_documents");

            migrationBuilder.DropColumn(
                name: "LedgerCode",
                table: "erp_inventory_stock_documents");

            migrationBuilder.DropColumn(
                name: "LedgerEntry",
                table: "erp_inventory_stock_documents");

            migrationBuilder.DropColumn(
                name: "LedgerReason",
                table: "erp_inventory_stock_documents");

            migrationBuilder.DropColumn(
                name: "LedgerStatus",
                table: "erp_inventory_stock_documents");
        }
    }
}
