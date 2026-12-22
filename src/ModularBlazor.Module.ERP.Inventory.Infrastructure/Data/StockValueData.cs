using Microsoft.EntityFrameworkCore;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data;

/// <summary>The stock value from the moves: signed sums up to a date, so any date can be asked.</summary>
public sealed class StockValueData(InventoryDbContext context) : IStockValueData
{
    public async Task<IReadOnlyList<StockValueRow>> RowsAsync(string company, DateOnly asOf, string? warehouse, string? item, CancellationToken ct)
    {
        var moves = context.StockMoves.AsNoTracking().Where(m => m.CompanyCode == company && m.Date <= asOf);
        if (warehouse is not null) moves = moves.Where(m => m.WarehouseCode == warehouse);
        if (item is not null) moves = moves.Where(m => m.ItemCode == item);

        var rows = await moves.GroupBy(m => new { m.ItemCode, m.WarehouseCode, m.LocationCode, m.Lot })
            .Select(g => new { g.Key.ItemCode, g.Key.WarehouseCode, g.Key.LocationCode, g.Key.Lot, Expiry = g.Max(m => m.ExpiryDate), Quantity = g.Sum(m => m.Quantity), Value = g.Sum(m => m.Value) })
            .ToListAsync(ct);
        return [.. rows.Where(r => r.Quantity != 0 || r.Value != 0).Select(r => new StockValueRow(r.ItemCode, r.WarehouseCode, r.LocationCode, r.Lot, r.Expiry, r.Quantity, r.Value))];
    }

    /// <summary>Receipts against an order (and their reversals): the documents of type <c>goods-received</c>, which credit goods received, not invoiced.</summary>
    public async Task<decimal> ReceivedValueAsync(string company, DateOnly asOf, CancellationToken ct)
    {
        var documents = context.StockDocuments.AsNoTracking().Where(d => d.CompanyCode == company && d.OrderNumber != null && !d.CustomerReturn).Select(d => d.Id);
        return await context.StockMoves.AsNoTracking()
            .Where(m => m.CompanyCode == company && m.Date <= asOf && m.Kind == StockKind.Receipt && documents.Contains(m.DocumentId))
            .SumAsync(m => (decimal?)m.Value, ct) ?? 0m;
    }
}
