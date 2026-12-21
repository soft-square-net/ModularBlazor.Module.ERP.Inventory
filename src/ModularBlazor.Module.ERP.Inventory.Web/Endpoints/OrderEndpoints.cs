using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

/// <summary>Purchasing's orders as Inventory knows them: the ones a receipt can name, and what is left to receive on each line.</summary>
public static class OrderEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ListReceivableOrders");
        group.MapGet("/{company}/{number}", GetAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_GetOrder");
    }

    private static async Task<Results<Ok<IReadOnlyList<OrderSummary>>, ProblemHttpResult>> ListAsync(string company, ISender sender, CancellationToken ct, string? supplier = null) =>
        (await sender.Send(new ListReceivableOrdersQuery(company, supplier), ct)).ToOkResult();

    private static async Task<Results<Ok<OrderView>, ProblemHttpResult>> GetAsync(string company, string number, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetOrderQuery(company, number), ct)).ToOkResult();
}
