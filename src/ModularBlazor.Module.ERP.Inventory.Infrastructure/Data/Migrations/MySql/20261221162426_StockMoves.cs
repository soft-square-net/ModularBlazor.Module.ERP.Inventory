using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class StockMoves : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_balances",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    ItemCode = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    LocationCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_balances", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_counters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    DocumentType = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    LastNumber = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_counters", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_documents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Kind = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Status = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    Number = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    WarehouseCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    ToWarehouseCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true),
                    Reference = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    ReversesId = table.Column<int>(type: "int", nullable: true),
                    ReversesNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    ReversedByNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    CreatedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    PostedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    PostedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_documents", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_levels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    ItemCode = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    LastCost = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_levels", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_moves",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    DocumentId = table.Column<int>(type: "int", nullable: false),
                    DocumentNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    LineNumber = table.Column<int>(type: "int", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    ItemCode = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    LocationCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                    PostedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_moves", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "stock_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    LineNumber = table.Column<int>(type: "int", nullable: false),
                    ItemCode = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    LocationCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    ToLocationCode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: true),
                    PostedValue = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: true),
                    StockDocumentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stock_lines_erp_inventory_stock_documents_StockDocumentId",
                        column: x => x.StockDocumentId,
                        principalTable: "erp_inventory_stock_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_balances_TenantId",
                table: "erp_inventory_stock_balances",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_balances_TenantId_CompanyCode_ItemCode_W~",
                table: "erp_inventory_stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "LocationCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_counters_TenantId",
                table: "erp_inventory_stock_counters",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_counters_TenantId_CompanyCode_DocumentTy~",
                table: "erp_inventory_stock_counters",
                columns: new[] { "TenantId", "CompanyCode", "DocumentType", "Year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_documents_TenantId",
                table: "erp_inventory_stock_documents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_documents_TenantId_CompanyCode_Date",
                table: "erp_inventory_stock_documents",
                columns: new[] { "TenantId", "CompanyCode", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_documents_TenantId_CompanyCode_Number",
                table: "erp_inventory_stock_documents",
                columns: new[] { "TenantId", "CompanyCode", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_documents_TenantId_CompanyCode_ReversesId",
                table: "erp_inventory_stock_documents",
                columns: new[] { "TenantId", "CompanyCode", "ReversesId" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_levels_TenantId",
                table: "erp_inventory_stock_levels",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_levels_TenantId_CompanyCode_ItemCode_War~",
                table: "erp_inventory_stock_levels",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_moves_TenantId",
                table: "erp_inventory_stock_moves",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_moves_TenantId_CompanyCode_DocumentId",
                table: "erp_inventory_stock_moves",
                columns: new[] { "TenantId", "CompanyCode", "DocumentId" });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_moves_TenantId_CompanyCode_ItemCode_Ware~",
                table: "erp_inventory_stock_moves",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_lines_StockDocumentId",
                table: "stock_lines",
                column: "StockDocumentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "erp_inventory_stock_balances");

            migrationBuilder.DropTable(
                name: "erp_inventory_stock_counters");

            migrationBuilder.DropTable(
                name: "erp_inventory_stock_levels");

            migrationBuilder.DropTable(
                name: "erp_inventory_stock_moves");

            migrationBuilder.DropTable(
                name: "stock_lines");

            migrationBuilder.DropTable(
                name: "erp_inventory_stock_documents");
        }
    }
}
