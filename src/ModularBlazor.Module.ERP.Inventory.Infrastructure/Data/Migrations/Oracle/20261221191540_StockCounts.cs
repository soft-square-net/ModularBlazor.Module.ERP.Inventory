using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class StockCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_counts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Number = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                    WarehouseCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    LocationCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                    Status = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    Notes = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    StartedBy = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    AdjustmentId = table.Column<int>(type: "NUMBER(10)", nullable: true),
                    AdjustmentNumber = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_counts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "stock_count_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    LineNumber = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    ItemCode = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                    LocationCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Lot = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                    ExpiryDate = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                    Expected = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    Counted = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: true),
                    FromSnapshot = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    StockCountId = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_count_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stock_count_lines_erp_inventory_stock_counts_StockCountId",
                        column: x => x.StockCountId,
                        principalTable: "erp_inventory_stock_counts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_counts_TenantId",
                table: "erp_inventory_stock_counts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_counts_TenantId_CompanyCode_Number",
                table: "erp_inventory_stock_counts",
                columns: new[] { "TenantId", "CompanyCode", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_counts_TenantId_CompanyCode_StartedAt",
                table: "erp_inventory_stock_counts",
                columns: new[] { "TenantId", "CompanyCode", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_count_lines_StockCountId",
                table: "stock_count_lines",
                column: "StockCountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stock_count_lines");

            migrationBuilder.DropTable(
                name: "erp_inventory_stock_counts");
        }
    }
}
