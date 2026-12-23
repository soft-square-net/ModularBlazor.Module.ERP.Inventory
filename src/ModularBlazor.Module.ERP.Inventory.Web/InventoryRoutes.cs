using Carter;
using ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

namespace ModularBlazor.Module.ERP.Inventory.Web;

public sealed class InventoryRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Problem details for domain rules and lost races, on the module's own groups (module code, unloads with it).
        // One tag keeps one typed client (InventoryClient) for the module.
        WarehouseEndpoints.Map(app.MapGroup("/warehouses").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        SettingsEndpoints.Map(app.MapGroup("/settings").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        StockDocumentEndpoints.Map(app.MapGroup("/documents").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        StockCountEndpoints.Map(app.MapGroup("/counts").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        StockEndpoints.Map(app.MapGroup("/stock").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        ReportEndpoints.Map(app.MapGroup("/reports").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        OrderEndpoints.Map(app.MapGroup("/orders").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        SalesOrderEndpoints.Map(app.MapGroup("/sales-orders").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        ReplayEndpoints.Map(app.MapGroup("/replay").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
        ItemEndpoints.Map(app.MapGroup("/items").WithTags("Inventory").AddEndpointFilter<InventoryProblemsFilter>());
    }
}
