using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

public sealed record StockLevelDto(
    string ItemCode, string ItemNameEn, string ItemNameAr, string UnitCode, string WarehouseCode, decimal Quantity, decimal AverageCost, decimal Value);

public sealed record StockLevelPageDto(IReadOnlyList<StockLevelDto> Items, int Total);

/// <summary>What the warehouses hold, by item and warehouse. <c>Search</c> looks in the item code.</summary>
public sealed record ListStockQuery(string Company, string? Warehouse, string? Search, bool WithStockOnly, int Skip, int Take) : IQuery<Result<StockLevelPageDto>>;

public sealed class ListStockHandler(IReadRepository<StockLevel> levels, IReadRepository<ItemCopy> items) : IQueryHandler<ListStockQuery, Result<StockLevelPageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<StockLevelPageDto>> Handle(ListStockQuery query, CancellationToken ct)
    {
        var company = query.Company.Trim().ToUpperInvariant();
        var warehouse = string.IsNullOrWhiteSpace(query.Warehouse) ? null : query.Warehouse.Trim().ToUpperInvariant();
        var page = await levels.ListAsync(new StockLevelsSpec(company, warehouse, query.Search, query.WithStockOnly, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        var known = (await items.ListAsync(new ItemCopiesByCodesSpec([.. page.Select(l => l.ItemCode).Distinct()]), ct)).ToDictionary(i => i.Code);
        return new StockLevelPageDto(
            [.. page.Select(l => known.TryGetValue(l.ItemCode, out var item)
                ? new StockLevelDto(l.ItemCode, item.NameEn, item.NameAr, item.UnitCode, l.WarehouseCode, l.Quantity, l.AverageCost, l.Value)
                : new StockLevelDto(l.ItemCode, l.ItemCode, l.ItemCode, "", l.WarehouseCode, l.Quantity, l.AverageCost, l.Value))],
            await levels.CountAsync(new StockLevelsCountSpec(company, warehouse, query.Search, query.WithStockOnly), ct));
    }
}

/// <param name="Lot">The batch code or serial number of a tracked item; null for an item that is not tracked.</param>
public sealed record StockLocationDto(string LocationCode, decimal Quantity, string? Lot = null, DateOnly? Expiry = null);

/// <summary>Where in a warehouse an item is kept.</summary>
public sealed record ListStockLocationsQuery(string Company, string Warehouse, string Item) : IQuery<Result<IReadOnlyList<StockLocationDto>>>;

public sealed class ListStockLocationsHandler(IReadRepository<StockBalance> balances) : IQueryHandler<ListStockLocationsQuery, Result<IReadOnlyList<StockLocationDto>>>
{
    public async ValueTask<Result<IReadOnlyList<StockLocationDto>>> Handle(ListStockLocationsQuery query, CancellationToken ct)
    {
        var found = await balances.ListAsync(new StockBalancesSpec(query.Company.Trim().ToUpperInvariant(), query.Warehouse.Trim().ToUpperInvariant(), query.Item.Trim().ToUpperInvariant()), ct);
        return Result<IReadOnlyList<StockLocationDto>>.Success([.. found.Where(b => b.Quantity != 0).Select(b => new StockLocationDto(b.LocationCode, b.Quantity, b.Lot.Length == 0 ? null : b.Lot, b.ExpiryDate))]);
    }
}

public sealed record StockMoveDto(
    int Id, DateOnly Date, StockKind Kind, string DocumentNumber, int DocumentId, int LineNumber, string ItemCode, string WarehouseCode, string LocationCode,
    decimal Quantity, decimal UnitCost, decimal Value, string? Lot = null, DateOnly? Expiry = null);

public sealed record StockMovePageDto(IReadOnlyList<StockMoveDto> Items, int Total);

/// <summary>The moves, newest first: the history behind the numbers on hand.</summary>
public sealed record ListStockMovesQuery(string Company, string? Warehouse, string? Item, int Skip, int Take) : IQuery<Result<StockMovePageDto>>;

public sealed class ListStockMovesHandler(IReadRepository<StockMove> moves) : IQueryHandler<ListStockMovesQuery, Result<StockMovePageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<StockMovePageDto>> Handle(ListStockMovesQuery query, CancellationToken ct)
    {
        var company = query.Company.Trim().ToUpperInvariant();
        var warehouse = string.IsNullOrWhiteSpace(query.Warehouse) ? null : query.Warehouse.Trim().ToUpperInvariant();
        var item = string.IsNullOrWhiteSpace(query.Item) ? null : query.Item.Trim().ToUpperInvariant();
        var page = await moves.ListAsync(new StockMovesSpec(company, warehouse, item, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        return new StockMovePageDto(
            [.. page.Select(m => new StockMoveDto(m.Id, m.Date, m.Kind, m.DocumentNumber, m.DocumentId, m.LineNumber, m.ItemCode, m.WarehouseCode, m.LocationCode, m.Quantity, m.UnitCost, m.Value, m.Lot.Length == 0 ? null : m.Lot, m.ExpiryDate))],
            await moves.CountAsync(new StockMovesCountSpec(company, warehouse, item), ct));
    }
}

public sealed record ExpiringBatchDto(
    string ItemCode, string ItemNameEn, string ItemNameAr, string WarehouseCode, string LocationCode, string Batch, DateOnly Expiry, decimal Quantity,
    int DaysLeft);

public sealed record ExpiringBatchPageDto(IReadOnlyList<ExpiringBatchDto> Items, int Total);

/// <summary>
/// The batches that hold stock, soonest expiry first. <c>WithinDays</c> keeps those that expire within that many days from
/// <c>Today</c> (expired ones, with a negative number of days left, always show); left out, every batch with an expiry date.
/// </summary>
public sealed record ListExpiringBatchesQuery(string Company, string? Warehouse, int? WithinDays, DateOnly Today, int Skip, int Take) : IQuery<Result<ExpiringBatchPageDto>>;

public sealed class ListExpiringBatchesHandler(IReadRepository<StockBalance> balances, IReadRepository<ItemCopy> items)
    : IQueryHandler<ListExpiringBatchesQuery, Result<ExpiringBatchPageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<ExpiringBatchPageDto>> Handle(ListExpiringBatchesQuery query, CancellationToken ct)
    {
        var company = query.Company.Trim().ToUpperInvariant();
        var warehouse = string.IsNullOrWhiteSpace(query.Warehouse) ? null : query.Warehouse.Trim().ToUpperInvariant();
        DateOnly? upTo = query.WithinDays is { } days ? query.Today.AddDays(Math.Clamp(days, 0, 3650)) : null;
        var page = await balances.ListAsync(new ExpiringBatchesSpec(company, warehouse, upTo, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        var known = (await items.ListAsync(new ItemCopiesByCodesSpec([.. page.Select(b => b.ItemCode).Distinct()]), ct)).ToDictionary(i => i.Code);
        return new ExpiringBatchPageDto(
            [.. page.Select(b =>
            {
                known.TryGetValue(b.ItemCode, out var item);
                return new ExpiringBatchDto(b.ItemCode, item?.NameEn ?? b.ItemCode, item?.NameAr ?? b.ItemCode, b.WarehouseCode, b.LocationCode, b.Lot,
                    b.ExpiryDate!.Value, b.Quantity, b.ExpiryDate.Value.DayNumber - query.Today.DayNumber);
            })],
            await balances.CountAsync(new ExpiringBatchesCountSpec(company, warehouse, upTo), ct));
    }
}
