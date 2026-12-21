using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.Oracle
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
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    ItemCode = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    LocationCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_balances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_counters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    DocumentType = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Year = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastNumber = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_counters", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_documents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Kind = table.Column<string>(type: "NVARCHAR2(12)", maxLength: 12, nullable: false),
                    Status = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    Number = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                    Date = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    WarehouseCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    ToWarehouseCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                    Reference = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    ReversesId = table.Column<int>(type: "NUMBER(10)", nullable: true),
                    ReversesNumber = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                    ReversedByNumber = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                    CreatedBy = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    PostedBy = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    PostedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_documents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_levels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    ItemCode = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    LastCost = table.Column<decimal>(type: "DECIMAL(19,6)", precision: 19, scale: 6, nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_levels", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "erp_inventory_stock_moves",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    DocumentId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    DocumentNumber = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                    LineNumber = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Date = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    Kind = table.Column<string>(type: "NVARCHAR2(12)", maxLength: 12, nullable: false),
                    ItemCode = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    LocationCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitCost = table.Column<decimal>(type: "DECIMAL(19,6)", precision: 19, scale: 6, nullable: false),
                    PostedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_stock_moves", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "stock_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    LineNumber = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    ItemCode = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                    LocationCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    ToLocationCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                    Quantity = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitCost = table.Column<decimal>(type: "DECIMAL(19,6)", precision: 19, scale: 6, nullable: true),
                    PostedValue = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: true),
                    StockDocumentId = table.Column<int>(type: "NUMBER(10)", nullable: false)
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
                });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_balances_TenantId",
                table: "erp_inventory_stock_balances",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_LocationCode",
                table: "erp_inventory_stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "LocationCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_counters_TenantId",
                table: "erp_inventory_stock_counters",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_stock_counters_TenantId_CompanyCode_DocumentType_Year",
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
                name: "IX_erp_inventory_stock_levels_TenantId_CompanyCode_ItemCode_WarehouseCode",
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
                name: "IX_erp_inventory_stock_moves_TenantId_CompanyCode_ItemCode_WarehouseCode_Date",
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
