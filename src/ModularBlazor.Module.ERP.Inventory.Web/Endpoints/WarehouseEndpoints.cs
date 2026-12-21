using ModularBlazor.Module.ERP.Inventory.UseCases.Warehouses;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

public static class WarehouseEndpoints
{
    public sealed record NewWarehouse(string Code, string? NameEn, string? NameAr);
    public sealed record WarehouseEdit(int Version, string? NameEn, string? NameAr, bool IsActive, string? LedgerRole = null);
    public sealed record NewLocation(int Version, string Code, string? NameEn, string? NameAr);
    public sealed record LocationEdit(int Version, string? NameEn, string? NameAr, bool IsActive);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(InventoryPermissions.WarehousesRead).WithName("Inventory_ListWarehouses");
        group.MapPost("/{company}", CreateAsync).RequirePermission(InventoryPermissions.WarehousesWrite).WithName("Inventory_CreateWarehouse");
        group.MapPut("/{company}/{code}", UpdateAsync).RequirePermission(InventoryPermissions.WarehousesWrite).WithName("Inventory_UpdateWarehouse");
        group.MapPost("/{company}/{code}/locations", AddLocationAsync).RequirePermission(InventoryPermissions.WarehousesWrite).WithName("Inventory_AddLocation");
        group.MapPut("/{company}/{code}/locations/{location}", UpdateLocationAsync).RequirePermission(InventoryPermissions.WarehousesWrite).WithName("Inventory_UpdateLocation");
    }

    private static async Task<Results<Ok<IReadOnlyList<WarehouseDto>>, ProblemHttpResult>> ListAsync(string company, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListWarehousesQuery(company), ct)).ToOkResult();

    private static async Task<Results<Created<WarehouseDto>, ProblemHttpResult>> CreateAsync(string company, NewWarehouse b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateWarehouseCommand(company, b.Code, b.NameEn, b.NameAr), ct)).ToCreatedResult(w => $"warehouses/{company}/{w.Code}");

    private static async Task<Results<Ok<WarehouseDto>, ProblemHttpResult>> UpdateAsync(string company, string code, WarehouseEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateWarehouseCommand(company, code, b.Version, b.NameEn, b.NameAr, b.IsActive, b.LedgerRole), ct)).ToOkResult();

    private static async Task<Results<Ok<WarehouseDto>, ProblemHttpResult>> AddLocationAsync(string company, string code, NewLocation b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new AddLocationCommand(company, code, b.Version, b.Code, b.NameEn, b.NameAr), ct)).ToOkResult();

    private static async Task<Results<Ok<WarehouseDto>, ProblemHttpResult>> UpdateLocationAsync(
        string company, string code, string location, LocationEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateLocationCommand(company, code, location, b.Version, b.NameEn, b.NameAr, b.IsActive), ct)).ToOkResult();
}
