using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

/// <summary>Stock counts: start a sheet, count, close, approve (which posts the differences as an adjustment).</summary>
public static class StockCountEndpoints
{
    public sealed record NewCount(string Warehouse, string? Location, string? Notes);

    public sealed record CountLines(int Version, IReadOnlyList<CountInput> Rows);

    public sealed record CountVersion(int Version);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ListStockCounts");
        group.MapGet("/{company}/{id:int}", GetAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_GetStockCount");
        group.MapPost("/{company}", StartAsync).RequirePermission(InventoryPermissions.StockWrite).WithName("Inventory_StartStockCount");
        group.MapPut("/{company}/{id:int}/lines", SaveAsync).RequirePermission(InventoryPermissions.StockWrite).WithName("Inventory_SaveStockCountLines");
        group.MapPost("/{company}/{id:int}/close", CloseAsync).RequirePermission(InventoryPermissions.StockWrite).WithName("Inventory_CloseStockCount");
        group.MapPost("/{company}/{id:int}/reopen", ReopenAsync).RequirePermission(InventoryPermissions.StockWrite).WithName("Inventory_ReopenStockCount");
        group.MapPost("/{company}/{id:int}/cancel", CancelAsync).RequirePermission(InventoryPermissions.StockWrite).WithName("Inventory_CancelStockCount");
        group.MapPost("/{company}/{id:int}/approve", ApproveAsync).RequirePermission(InventoryPermissions.StockPost).WithName("Inventory_ApproveStockCount");
    }

    private static async Task<Results<Ok<StockCountPageDto>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, CountStatus? status = null, int skip = 0, int take = 20) =>
        (await sender.Send(new ListStockCountsQuery(company, status, skip, take), ct)).ToOkResult();

    private static async Task<Results<Ok<StockCountDto>, ProblemHttpResult>> GetAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetStockCountQuery(company, id), ct)).ToOkResult();

    private static async Task<Results<Created<StockCountDto>, ProblemHttpResult>> StartAsync(string company, NewCount b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new StartStockCountCommand(company, b.Warehouse, b.Location, b.Notes), ct)).ToCreatedResult(c => $"counts/{company}/{c.Id}");

    private static async Task<Results<Ok<StockCountDto>, ProblemHttpResult>> SaveAsync(string company, int id, CountLines b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SaveStockCountCommand(company, id, b.Version, b.Rows), ct)).ToOkResult();

    private static async Task<Results<Ok<StockCountDto>, ProblemHttpResult>> CloseAsync(string company, int id, CountVersion b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CloseStockCountCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<StockCountDto>, ProblemHttpResult>> ReopenAsync(string company, int id, CountVersion b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReopenStockCountCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<StockCountDto>, ProblemHttpResult>> CancelAsync(string company, int id, CountVersion b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CancelStockCountCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<StockCountDto>, ProblemHttpResult>> ApproveAsync(string company, int id, CountVersion b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ApproveStockCountCommand(company, id, b.Version), ct)).ToOkResult();
}
