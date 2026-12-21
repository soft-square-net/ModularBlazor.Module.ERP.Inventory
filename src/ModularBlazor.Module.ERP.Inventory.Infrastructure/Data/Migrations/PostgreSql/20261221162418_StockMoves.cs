using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class StockMoves : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_balances",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ItemCode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LocationCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_balances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "stock_counters",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DocumentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_counters", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "stock_documents",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    WarehouseCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ToWarehouseCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReversesId = table.Column<int>(type: "integer", nullable: true),
                    ReversesNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ReversedByNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PostedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PostedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_documents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "stock_levels",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ItemCode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    LastCost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_levels", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "stock_moves",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    DocumentNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    ItemCode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    WarehouseCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LocationCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    PostedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_moves", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "stock_lines",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    ItemCode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LocationCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ToLocationCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: true),
                    PostedValue = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: true),
                    StockDocumentId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stock_lines_stock_documents_StockDocumentId",
                        column: x => x.StockDocumentId,
                        principalSchema: "erp_inventory",
                        principalTable: "stock_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_TenantId",
                schema: "erp_inventory",
                table: "stock_balances",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_TenantId_CompanyCode_ItemCode_WarehouseCode_~",
                schema: "erp_inventory",
                table: "stock_balances",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "LocationCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_counters_TenantId",
                schema: "erp_inventory",
                table: "stock_counters",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_counters_TenantId_CompanyCode_DocumentType_Year",
                schema: "erp_inventory",
                table: "stock_counters",
                columns: new[] { "TenantId", "CompanyCode", "DocumentType", "Year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_documents_TenantId",
                schema: "erp_inventory",
                table: "stock_documents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_documents_TenantId_CompanyCode_Date",
                schema: "erp_inventory",
                table: "stock_documents",
                columns: new[] { "TenantId", "CompanyCode", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_documents_TenantId_CompanyCode_Number",
                schema: "erp_inventory",
                table: "stock_documents",
                columns: new[] { "TenantId", "CompanyCode", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_documents_TenantId_CompanyCode_ReversesId",
                schema: "erp_inventory",
                table: "stock_documents",
                columns: new[] { "TenantId", "CompanyCode", "ReversesId" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_levels_TenantId",
                schema: "erp_inventory",
                table: "stock_levels",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_levels_TenantId_CompanyCode_ItemCode_WarehouseCode",
                schema: "erp_inventory",
                table: "stock_levels",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_lines_StockDocumentId",
                schema: "erp_inventory",
                table: "stock_lines",
                column: "StockDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_moves_TenantId",
                schema: "erp_inventory",
                table: "stock_moves",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_moves_TenantId_CompanyCode_DocumentId",
                schema: "erp_inventory",
                table: "stock_moves",
                columns: new[] { "TenantId", "CompanyCode", "DocumentId" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_moves_TenantId_CompanyCode_ItemCode_WarehouseCode_Date",
                schema: "erp_inventory",
                table: "stock_moves",
                columns: new[] { "TenantId", "CompanyCode", "ItemCode", "WarehouseCode", "Date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stock_balances",
                schema: "erp_inventory");

            migrationBuilder.DropTable(
                name: "stock_counters",
                schema: "erp_inventory");

            migrationBuilder.DropTable(
                name: "stock_levels",
                schema: "erp_inventory");

            migrationBuilder.DropTable(
                name: "stock_lines",
                schema: "erp_inventory");

            migrationBuilder.DropTable(
                name: "stock_moves",
                schema: "erp_inventory");

            migrationBuilder.DropTable(
                name: "stock_documents",
                schema: "erp_inventory");
        }
    }
}
