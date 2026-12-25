using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class ProductionRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProductionOrder",
                schema: "erp_inventory",
                table: "stock_documents",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "production_requests",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestId = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    OrderNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    IsPosted = table.Column<bool>(type: "bit", nullable: false),
                    DocumentNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Answer = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_production_requests", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_production_requests_TenantId",
                schema: "erp_inventory",
                table: "production_requests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_production_requests_TenantId_CompanyCode_RequestId",
                schema: "erp_inventory",
                table: "production_requests",
                columns: new[] { "TenantId", "CompanyCode", "RequestId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "production_requests",
                schema: "erp_inventory");

            migrationBuilder.DropColumn(
                name: "ProductionOrder",
                schema: "erp_inventory",
                table: "stock_documents");
        }
    }
}
