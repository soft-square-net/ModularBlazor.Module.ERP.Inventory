using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ProductionRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProductionOrder",
                table: "erp_inventory_stock_documents",
                type: "NVARCHAR2(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "erp_inventory_production_requests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    RequestId = table.Column<string>(type: "NVARCHAR2(80)", maxLength: 80, nullable: false),
                    OrderNumber = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                    Kind = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    IsPosted = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    DocumentNumber = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                    Reason = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    Answer = table.Column<string>(type: "NVARCHAR2(2000)", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_production_requests", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_production_requests_TenantId",
                table: "erp_inventory_production_requests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_production_requests_TenantId_CompanyCode_RequestId",
                table: "erp_inventory_production_requests",
                columns: new[] { "TenantId", "CompanyCode", "RequestId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "erp_inventory_production_requests");

            migrationBuilder.DropColumn(
                name: "ProductionOrder",
                table: "erp_inventory_stock_documents");
        }
    }
}
