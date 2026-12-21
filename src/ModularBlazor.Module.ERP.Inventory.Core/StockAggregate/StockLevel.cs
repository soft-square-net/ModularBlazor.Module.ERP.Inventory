namespace ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

/// <summary>
/// What a warehouse holds of one item, in the company's currency: the quantity, what it is worth, and from the two the
/// moving average cost. Every move adds to it, so its quantity and value are always the sums of the item's moves in the
/// warehouse. <see cref="Version"/> moves with every change, so two postings of the same item never overwrite each other.
/// </summary>
public sealed class StockLevel : AggregateRoot<int>, ITenantOwned
{
    private StockLevel() { } // EF Core

    public StockLevel(string companyCode, string itemCode, string warehouseCode) =>
        (CompanyCode, ItemCode, WarehouseCode) = (companyCode, itemCode, warehouseCode);

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string ItemCode { get; private set; } = "";
    public string WarehouseCode { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal Value { get; private set; }

    /// <summary>The cost of the last receipt: the cost of an issue when nothing is on hand to average.</summary>
    public decimal LastCost { get; private set; }

    public int Version { get; private set; }

    /// <summary>The moving average cost, or the last cost when nothing (or less than nothing) is on hand.</summary>
    public decimal AverageCost => Quantity > 0 && Value > 0 ? Rules.Cost(Value / Quantity) : LastCost;

    /// <summary>What an issue of <paramref name="quantity"/> takes out at the average cost; an issue of everything takes everything.</summary>
    public decimal ValueOfIssue(decimal quantity) => quantity == Quantity ? Value : Rules.Money(quantity * AverageCost);

    /// <summary>Puts a move in: positive for stock in, negative for stock out. The value has the sign of the quantity.</summary>
    public void Add(decimal quantity, decimal value, decimal? lastCost = null)
    {
        Quantity += quantity;
        Value += value;
        if (lastCost is { } cost) LastCost = cost;
        Version++;
    }
}

/// <summary>What one location of a warehouse holds of one item.</summary>
public sealed class StockBalance : AggregateRoot<int>, ITenantOwned
{
    private StockBalance() { } // EF Core

    public StockBalance(string companyCode, string itemCode, string warehouseCode, string locationCode) =>
        (CompanyCode, ItemCode, WarehouseCode, LocationCode) = (companyCode, itemCode, warehouseCode, locationCode);

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string ItemCode { get; private set; } = "";
    public string WarehouseCode { get; private set; } = "";
    public string LocationCode { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public int Version { get; private set; }

    public void Add(decimal quantity)
    {
        Quantity += quantity;
        Version++;
    }
}

/// <summary>
/// One change of stock: written when a document is posted and never changed or removed. A mistake is corrected by
/// reversing the document, which writes the opposite moves.
/// </summary>
public sealed class StockMove : AggregateRoot<int>, ITenantOwned
{
    private StockMove() { } // EF Core

    public StockMove(
        string companyCode, int documentId, string documentNumber, int lineNumber, DateOnly date, StockKind kind, string itemCode,
        string warehouseCode, string locationCode, decimal quantity, decimal value, DateTimeOffset postedAt)
    {
        (CompanyCode, DocumentId, DocumentNumber, LineNumber, Date, Kind) = (companyCode, documentId, documentNumber, lineNumber, date, kind);
        (ItemCode, WarehouseCode, LocationCode, Quantity, Value, PostedAt) = (itemCode, warehouseCode, locationCode, quantity, value, postedAt);
        UnitCost = quantity == 0 ? 0 : Rules.Cost(value / quantity);
    }

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public int DocumentId { get; private set; }
    public string DocumentNumber { get; private set; } = "";
    public int LineNumber { get; private set; }
    public DateOnly Date { get; private set; }
    public StockKind Kind { get; private set; }
    public string ItemCode { get; private set; } = "";
    public string WarehouseCode { get; private set; } = "";
    public string LocationCode { get; private set; } = "";

    /// <summary>Positive in, negative out.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Same sign as the quantity.</summary>
    public decimal Value { get; private set; }

    public decimal UnitCost { get; private set; }
    public DateTimeOffset PostedAt { get; private set; }
}

/// <summary>A company's levels, optionally of one warehouse or item, by item then warehouse.</summary>
public sealed class StockLevelsSpec : Specification<StockLevel>
{
    public StockLevelsSpec(string companyCode, string? warehouseCode, string? itemText, bool withStockOnly, int skip, int take)
    {
        Query.Where(l => l.CompanyCode == companyCode);
        if (warehouseCode is not null) Query.Where(l => l.WarehouseCode == warehouseCode);
        if (!string.IsNullOrWhiteSpace(itemText))
        {
            var text = itemText.Trim().ToUpperInvariant();
            Query.Where(l => l.ItemCode.Contains(text));
        }
        if (withStockOnly) Query.Where(l => l.Quantity != 0);
        Query.OrderBy(l => l.ItemCode).ThenBy(l => l.WarehouseCode).Skip(skip).Take(take).AsNoTracking();
    }
}

public sealed class StockLevelsCountSpec : Specification<StockLevel>
{
    public StockLevelsCountSpec(string companyCode, string? warehouseCode, string? itemText, bool withStockOnly)
    {
        Query.Where(l => l.CompanyCode == companyCode);
        if (warehouseCode is not null) Query.Where(l => l.WarehouseCode == warehouseCode);
        if (!string.IsNullOrWhiteSpace(itemText))
        {
            var text = itemText.Trim().ToUpperInvariant();
            Query.Where(l => l.ItemCode.Contains(text));
        }
        if (withStockOnly) Query.Where(l => l.Quantity != 0);
    }
}

/// <summary>The locations holding an item in a warehouse.</summary>
public sealed class StockBalancesSpec : Specification<StockBalance>
{
    public StockBalancesSpec(string companyCode, string warehouseCode, string itemCode) =>
        Query.Where(b => b.CompanyCode == companyCode && b.WarehouseCode == warehouseCode && b.ItemCode == itemCode)
            .OrderBy(b => b.LocationCode).AsNoTracking();
}

/// <summary>The moves of a company, newest first, optionally of one item or warehouse.</summary>
public sealed class StockMovesSpec : Specification<StockMove>
{
    public StockMovesSpec(string companyCode, string? warehouseCode, string? itemCode, int skip, int take)
    {
        Query.Where(m => m.CompanyCode == companyCode);
        if (warehouseCode is not null) Query.Where(m => m.WarehouseCode == warehouseCode);
        if (itemCode is not null) Query.Where(m => m.ItemCode == itemCode);
        Query.OrderByDescending(m => m.Date).ThenByDescending(m => m.Id).Skip(skip).Take(take).AsNoTracking();
    }
}

public sealed class StockMovesCountSpec : Specification<StockMove>
{
    public StockMovesCountSpec(string companyCode, string? warehouseCode, string? itemCode)
    {
        Query.Where(m => m.CompanyCode == companyCode);
        if (warehouseCode is not null) Query.Where(m => m.WarehouseCode == warehouseCode);
        if (itemCode is not null) Query.Where(m => m.ItemCode == itemCode);
    }
}

/// <summary>The moves a document wrote, in line order.</summary>
public sealed class DocumentMovesSpec : Specification<StockMove>
{
    public DocumentMovesSpec(string companyCode, int documentId) =>
        Query.Where(m => m.CompanyCode == companyCode && m.DocumentId == documentId).OrderBy(m => m.Id).AsNoTracking();
}
