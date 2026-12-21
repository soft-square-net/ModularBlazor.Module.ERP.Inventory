using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class OrderReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OrderLine",
                schema: "erp_inventory",
                table: "stock_lines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrderNumber",
                schema: "erp_inventory",
                table: "stock_documents",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "purchase_orders",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Number = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SupplierCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    SourceVersion = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_orders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "purchase_tolerances",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    SourceVersion = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_tolerances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_lines",
                schema: "erp_inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LineNumber = table.Column<int>(type: "int", nullable: false),
                    ItemCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                    ReceivedQuantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    OrderCopyId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_order_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_purchase_order_lines_purchase_orders_OrderCopyId",
                        column: x => x.OrderCopyId,
                        principalSchema: "erp_inventory",
                        principalTable: "purchase_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_documents_TenantId_CompanyCode_OrderNumber",
                schema: "erp_inventory",
                table: "stock_documents",
                columns: new[] { "TenantId", "CompanyCode", "OrderNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_lines_OrderCopyId",
                schema: "erp_inventory",
                table: "purchase_order_lines",
                column: "OrderCopyId");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_TenantId",
                schema: "erp_inventory",
                table: "purchase_orders",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_TenantId_CompanyCode_Number",
                schema: "erp_inventory",
                table: "purchase_orders",
                columns: new[] { "TenantId", "CompanyCode", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_tolerances_TenantId",
                schema: "erp_inventory",
                table: "purchase_tolerances",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_tolerances_TenantId_CompanyCode",
                schema: "erp_inventory",
                table: "purchase_tolerances",
                columns: new[] { "TenantId", "CompanyCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_order_lines",
                schema: "erp_inventory");

            migrationBuilder.DropTable(
                name: "purchase_tolerances",
                schema: "erp_inventory");

            migrationBuilder.DropTable(
                name: "purchase_orders",
                schema: "erp_inventory");

            migrationBuilder.DropIndex(
                name: "IX_stock_documents_TenantId_CompanyCode_OrderNumber",
                schema: "erp_inventory",
                table: "stock_documents");

            migrationBuilder.DropColumn(
                name: "OrderLine",
                schema: "erp_inventory",
                table: "stock_lines");

            migrationBuilder.DropColumn(
                name: "OrderNumber",
                schema: "erp_inventory",
                table: "stock_documents");
        }
    }
}
