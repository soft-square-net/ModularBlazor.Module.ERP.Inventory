using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class StockTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode",
                schema: "erp_inventory",
                table: "stock_balances");

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpiryDate",
                schema: "erp_inventory",
                table: "stock_moves",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lot",
                schema: "erp_inventory",
                table: "stock_moves",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "*");

            migrationBuilder.AddColumn<string>(
                name: "BatchCode",
                schema: "erp_inventory",
                table: "stock_lines",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpiryDate",
                schema: "erp_inventory",
                table: "stock_lines",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Serials",
                schema: "erp_inventory",
                table: "stock_lines",
                type: "nvarchar(max)",
                maxLength: 20000,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpiryDate",
                schema: "erp_inventory",
                table: "stock_balances",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lot",
                schema: "erp_inventory",
                table: "stock_balances",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "*");

            migrationBuilder.AddColumn<decimal>(
                name: "UnitCost",
                schema: "erp_inventory",
                table: "stock_balances",
                type: "decimal(19,6)",
                precision: 19,
                scale: 6,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_TenantId_CompanyCode_ItemCode_Lot",
                schema: "erp_inventory",
                table: "stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "Lot" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode_Lot",
                schema: "erp_inventory",
                table: "stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "LocationCode", "Lot" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_stock_balances_TenantId_CompanyCode_ItemCode_Lot",
                schema: "erp_inventory",
                table: "stock_balances");

            migrationBuilder.DropIndex(
                name: "IX_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode_Lot",
                schema: "erp_inventory",
                table: "stock_balances");

            migrationBuilder.DropColumn(
                name: "ExpiryDate",
                schema: "erp_inventory",
                table: "stock_moves");

            migrationBuilder.DropColumn(
                name: "Lot",
                schema: "erp_inventory",
                table: "stock_moves");

            migrationBuilder.DropColumn(
                name: "BatchCode",
                schema: "erp_inventory",
                table: "stock_lines");

            migrationBuilder.DropColumn(
                name: "ExpiryDate",
                schema: "erp_inventory",
                table: "stock_lines");

            migrationBuilder.DropColumn(
                name: "Serials",
                schema: "erp_inventory",
                table: "stock_lines");

            migrationBuilder.DropColumn(
                name: "ExpiryDate",
                schema: "erp_inventory",
                table: "stock_balances");

            migrationBuilder.DropColumn(
                name: "Lot",
                schema: "erp_inventory",
                table: "stock_balances");

            migrationBuilder.DropColumn(
                name: "UnitCost",
                schema: "erp_inventory",
                table: "stock_balances");

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode",
                schema: "erp_inventory",
                table: "stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "LocationCode" },
                unique: true);
        }
    }
}
