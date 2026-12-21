using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class StockTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_erp_inventory_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode",
                table: "erp_inventory_stock_balances");

            migrationBuilder.AddColumn<string>(
                name: "BatchCode",
                table: "stock_lines",
                type: "NVARCHAR2(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpiryDate",
                table: "stock_lines",
                type: "NVARCHAR2(10)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Serials",
                table: "stock_lines",
                type: "NCLOB",
                maxLength: 20000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpiryDate",
                table: "erp_inventory_stock_moves",
                type: "NVARCHAR2(10)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lot",
                table: "erp_inventory_stock_moves",
                type: "NVARCHAR2(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "*");

            migrationBuilder.AddColumn<string>(
                name: "ExpiryDate",
                table: "erp_inventory_stock_balances",
                type: "NVARCHAR2(10)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lot",
                table: "erp_inventory_stock_balances",
                type: "NVARCHAR2(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "*");

            migrationBuilder.AddColumn<decimal>(
                name: "UnitCost",
                table: "erp_inventory_stock_balances",
                type: "DECIMAL(19,6)",
                precision: 19,
                scale: 6,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_balances_TenantId_CompanyCode_ItemCode_Lot",
                table: "erp_inventory_stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "Lot" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode_Lot",
                table: "erp_inventory_stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "LocationCode", "Lot" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_erp_inventory_stock_balances_TenantId_CompanyCode_ItemCode_Lot",
                table: "erp_inventory_stock_balances");

            migrationBuilder.DropIndex(
                name: "IX_erp_inventory_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode_Lot",
                table: "erp_inventory_stock_balances");

            migrationBuilder.DropColumn(
                name: "BatchCode",
                table: "stock_lines");

            migrationBuilder.DropColumn(
                name: "ExpiryDate",
                table: "stock_lines");

            migrationBuilder.DropColumn(
                name: "Serials",
                table: "stock_lines");

            migrationBuilder.DropColumn(
                name: "ExpiryDate",
                table: "erp_inventory_stock_moves");

            migrationBuilder.DropColumn(
                name: "Lot",
                table: "erp_inventory_stock_moves");

            migrationBuilder.DropColumn(
                name: "ExpiryDate",
                table: "erp_inventory_stock_balances");

            migrationBuilder.DropColumn(
                name: "Lot",
                table: "erp_inventory_stock_balances");

            migrationBuilder.DropColumn(
                name: "UnitCost",
                table: "erp_inventory_stock_balances");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode",
                table: "erp_inventory_stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "LocationCode" },
                unique: true);
        }
    }
}
