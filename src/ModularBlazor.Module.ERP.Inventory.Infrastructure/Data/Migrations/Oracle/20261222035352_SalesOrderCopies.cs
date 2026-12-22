using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class SalesOrderCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "erp_inventory_sales_orders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    CompanyCode = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Number = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                    Revision = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Status = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    CustomerCode = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                    SourceVersion = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_erp_inventory_sales_orders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sales_order_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    LineNumber = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    ItemCode = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                    Quantity = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    DeliveredQuantity = table.Column<decimal>(type: "DECIMAL(19,4)", precision: 19, scale: 4, nullable: false),
                    SalesOrderCopyId = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_order_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_sales_order_lines_erp_inventory_sales_orders_SalesOrderCopyId",
                        column: x => x.SalesOrderCopyId,
                        principalTable: "erp_inventory_sales_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_sales_orders_TenantId",
                table: "erp_inventory_sales_orders",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_erp_inventory_sales_orders_TenantId_CompanyCode_Number",
                table: "erp_inventory_sales_orders",
                columns: new[] { "TenantId", "CompanyCode", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sales_order_lines_SalesOrderCopyId",
                table: "sales_order_lines",
                column: "SalesOrderCopyId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sales_order_lines");

            migrationBuilder.DropTable(
                name: "erp_inventory_sales_orders");
        }
    }
}
