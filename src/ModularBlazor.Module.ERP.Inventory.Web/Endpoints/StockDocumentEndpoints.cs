using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

public static class StockDocumentEndpoints
{
    public sealed record StockDocumentInput(
        StockKind Kind, string Warehouse, string? ToWarehouse, DateOnly Date, string? Reference, string? Notes, IReadOnlyList<StockLineInput> Lines,
        string? Order = null);

    public sealed record StockDocumentEdit(
        int Version, string Warehouse, string? ToWarehouse, DateOnly Date, string? Reference, string? Notes, IReadOnlyList<StockLineInput> Lines);

    public sealed record VersionRequest(int Version);

    public sealed record ReverseRequest(int Version, DateOnly? Date);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ListStockDocuments");
        group.MapGet("/{company}/{id:int}", GetAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_GetStockDocument");
        group.MapPost("/{company}", CreateAsync).RequirePermission(InventoryPermissions.StockWrite).WithName("Inventory_CreateStockDocument");
        group.MapPut("/{company}/{id:int}", UpdateAsync).RequirePermission(InventoryPermissions.StockWrite).WithName("Inventory_UpdateStockDocument");
        group.MapDelete("/{company}/{id:int}", DeleteAsync).RequirePermission(InventoryPermissions.StockWrite).WithName("Inventory_DeleteStockDocument");
        group.MapPost("/{company}/{id:int}/post", PostAsync).RequirePermission(InventoryPermissions.StockPost).WithName("Inventory_PostStockDocument");
        group.MapPost("/{company}/{id:int}/ledger", RetryLedgerAsync).RequirePermission(InventoryPermissions.StockPost).WithName("Inventory_RetryStockDocumentLedger");
        group.MapPost("/{company}/{id:int}/reverse", ReverseAsync).RequirePermission(InventoryPermissions.StockPost).WithName("Inventory_ReverseStockDocument");
    }

    private static async Task<Results<Ok<StockDocumentPageDto>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, StockKind? kind = null, StockStatus? status = null, string? warehouse = null, int skip = 0, int take = 20) =>
        (await sender.Send(new ListStockDocumentsQuery(company, kind, status, warehouse, skip, take), ct)).ToOkResult();

    private static async Task<Results<Ok<StockDocumentDto>, ProblemHttpResult>> GetAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetStockDocumentQuery(company, id), ct)).ToOkResult();

    private static async Task<Results<Created<StockDocumentDto>, ProblemHttpResult>> CreateAsync(string company, StockDocumentInput b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateStockDocumentCommand(company, b.Kind, b.Warehouse, b.ToWarehouse, b.Date, b.Reference, b.Notes, b.Lines, b.Order), ct))
            .ToCreatedResult(d => $"documents/{company}/{d.Id}");

    private static async Task<Results<Ok<StockDocumentDto>, ProblemHttpResult>> UpdateAsync(string company, int id, StockDocumentEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateStockDocumentCommand(company, id, b.Version, b.Warehouse, b.ToWarehouse, b.Date, b.Reference, b.Notes, b.Lines), ct)).ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string company, int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteStockDocumentCommand(company, id, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<StockDocumentDto>, ProblemHttpResult>> PostAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PostStockDocumentCommand(company, id, b.Version), ct)).ToOkResult();

    /// <summary>Sends a document Finance refused to Finance again.</summary>
    private static async Task<Results<Ok<StockDocumentDto>, ProblemHttpResult>> RetryLedgerAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new RetryLedgerCommand(company, id), ct)).ToOkResult();

    private static async Task<Results<Ok<StockDocumentDto>, ProblemHttpResult>> ReverseAsync(string company, int id, ReverseRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReverseStockDocumentCommand(company, id, b.Version, b.Date), ct)).ToOkResult();
}
