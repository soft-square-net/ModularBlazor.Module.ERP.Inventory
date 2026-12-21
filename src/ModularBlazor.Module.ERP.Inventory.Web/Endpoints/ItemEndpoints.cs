using ModularBlazor.Module.ERP.Inventory.UseCases.Items;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

public static class ItemEndpoints
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", ListAsync).RequirePermission(InventoryPermissions.ItemsRead).WithName("Inventory_ListItems");

    private static async Task<Results<Ok<ItemPage>, ProblemHttpResult>> ListAsync(
        ISender sender, CancellationToken ct, string? search = null, bool stockableOnly = false, int page = 1, int pageSize = 20) =>
        (await sender.Send(new ListItemsQuery(search, stockableOnly, page, pageSize), ct)).ToOkResult();
}
