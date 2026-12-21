using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.MySql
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
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Number = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    WarehouseCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    LocationCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true),
                    Status = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    StartedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    StartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    AdjustmentId = table.Column<int>(type: "int", nullable: true),
                    AdjustmentNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_counts", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "stock_count_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    LineNumber = table.Column<int>(type: "int", nullable: false),
                    ItemCode = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    LocationCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Lot = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Expected = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Counted = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: true),
                    FromSnapshot = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    StockCountId = table.Column<int>(type: "int", nullable: false)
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
                })
                .Annotation("MySQL:Charset", "utf8mb4");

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
