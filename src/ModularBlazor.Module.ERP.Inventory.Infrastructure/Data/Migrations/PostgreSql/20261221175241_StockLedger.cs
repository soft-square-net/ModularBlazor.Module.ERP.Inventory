using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class StockLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LedgerRole",
                schema: "erp_inventory",
                table: "warehouses",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "stock");

            migrationBuilder.AddColumn<int>(
                name: "LedgerAttempt",
                schema: "erp_inventory",
                table: "stock_documents",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "LedgerCode",
                schema: "erp_inventory",
                table: "stock_documents",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LedgerEntry",
                schema: "erp_inventory",
                table: "stock_documents",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LedgerReason",
                schema: "erp_inventory",
                table: "stock_documents",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LedgerStatus",
                schema: "erp_inventory",
                table: "stock_documents",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "None");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LedgerRole",
                schema: "erp_inventory",
                table: "warehouses");

            migrationBuilder.DropColumn(
                name: "LedgerAttempt",
                schema: "erp_inventory",
                table: "stock_documents");

            migrationBuilder.DropColumn(
                name: "LedgerCode",
                schema: "erp_inventory",
                table: "stock_documents");

            migrationBuilder.DropColumn(
                name: "LedgerEntry",
                schema: "erp_inventory",
                table: "stock_documents");

            migrationBuilder.DropColumn(
                name: "LedgerReason",
                schema: "erp_inventory",
                table: "stock_documents");

            migrationBuilder.DropColumn(
                name: "LedgerStatus",
                schema: "erp_inventory",
                table: "stock_documents");
        }
    }
}
