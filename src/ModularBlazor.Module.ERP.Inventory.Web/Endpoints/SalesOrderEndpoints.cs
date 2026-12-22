using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

/// <summary>Sales' orders as Inventory knows them: the ones a delivery can name, and what is left to deliver on each line.</summary>
public static class SalesOrderEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ListDeliverableOrders");
        group.MapGet("/{company}/{number}", GetAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_GetSalesOrder");
    }

    private static async Task<Results<Ok<IReadOnlyList<SalesOrderSummary>>, ProblemHttpResult>> ListAsync(string company, ISender sender, CancellationToken ct, string? customer = null, bool returnable = false) =>
        (await sender.Send(new ListDeliverableOrdersQuery(company, customer, returnable), ct)).ToOkResult();

    private static async Task<Results<Ok<SalesOrderView>, ProblemHttpResult>> GetAsync(string company, string number, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetSalesOrderQuery(company, number), ct)).ToOkResult();
}
