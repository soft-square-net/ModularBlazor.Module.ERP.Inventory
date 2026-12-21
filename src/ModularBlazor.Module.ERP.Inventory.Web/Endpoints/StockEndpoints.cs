using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

/// <summary>What the warehouses hold, and the moves behind it. Read only: stock changes by posting documents.</summary>
public static class StockEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ListStock");
        group.MapGet("/{company}/{warehouse}/{item}/locations", LocationsAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ListStockLocations");
        group.MapGet("/{company}/expiry", ExpiryAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ListExpiringBatches");
        group.MapGet("/{company}/moves", MovesAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ListStockMoves");
    }

    private static async Task<Results<Ok<StockLevelPageDto>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, string? warehouse = null, string? search = null, bool withStockOnly = true, int skip = 0, int take = 20) =>
        (await sender.Send(new ListStockQuery(company, warehouse, search, withStockOnly, skip, take), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<StockLocationDto>>, ProblemHttpResult>> LocationsAsync(
        string company, string warehouse, string item, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListStockLocationsQuery(company, warehouse, item), ct)).ToOkResult();

    /// <summary>The batches with stock, soonest expiry first; <c>withinDays</c> keeps those expiring within that many days (and the expired).</summary>
    private static async Task<Results<Ok<ExpiringBatchPageDto>, ProblemHttpResult>> ExpiryAsync(
        string company, ISender sender, TimeProvider clock, CancellationToken ct, string? warehouse = null, int? withinDays = null, int skip = 0, int take = 20) =>
        (await sender.Send(new ListExpiringBatchesQuery(company, warehouse, withinDays, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), skip, take), ct)).ToOkResult();

    private static async Task<Results<Ok<StockMovePageDto>, ProblemHttpResult>> MovesAsync(
        string company, ISender sender, CancellationToken ct, string? warehouse = null, string? item = null, int skip = 0, int take = 20) =>
        (await sender.Send(new ListStockMovesQuery(company, warehouse, item, skip, take), ct)).ToOkResult();
}
