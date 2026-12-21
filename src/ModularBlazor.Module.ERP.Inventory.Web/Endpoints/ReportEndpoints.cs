using ModularBlazor.Module.ERP.Inventory.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

public static class ReportEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/stock-value/{company}", ValueAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_StockValue");
        group.MapGet("/stock-value/{company}/totals", TotalsAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_StockValueTotals");
        group.MapGet("/stock-value/{company}/export", ExportAsync).RequirePermission(InventoryPermissions.StockRead).WithName("Inventory_ExportStockValue");
    }

    private static DateOnly Today() => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>What the stock is worth at a date (today when left out), by warehouse, item, location and batch or serial number.</summary>
    private static async Task<Results<Ok<StockValueReport>, ProblemHttpResult>> ValueAsync(
        string company, ISender sender, CancellationToken ct, DateOnly? asOf = null, string? warehouse = null, string? item = null) =>
        (await sender.Send(new StockValueQuery(company, asOf ?? Today(), warehouse, item), ct)).ToOkResult();

    /// <summary>The company's stock value and the value received, which Finance's period close compares with the ledger.</summary>
    private static async Task<Results<Ok<StockValueTotals>, ProblemHttpResult>> TotalsAsync(string company, DateOnly asOf, ISender sender, CancellationToken ct) =>
        (await sender.Send(new StockValueTotalsQuery(company, asOf), ct)).ToOkResult();

    private static async Task<Results<Ok<ExportDto>, ProblemHttpResult>> ExportAsync(
        string company, ISender sender, CancellationToken ct, DateOnly? asOf = null, string? warehouse = null, string? item = null, bool arabic = false) =>
        (await sender.Send(new ExportStockValueQuery(company, asOf ?? Today(), warehouse, item, arabic), ct)).ToOkResult();
}
