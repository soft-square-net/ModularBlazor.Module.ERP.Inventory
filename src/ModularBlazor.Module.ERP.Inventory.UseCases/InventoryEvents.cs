namespace ModularBlazor.Module.ERP.Inventory.UseCases;

/// <summary>
/// The module's integration events. Each carries the whole record. Never change a published version's data: add a
/// <c>v2</c> next to it.
/// </summary>
public static class InventoryEvents
{
    public const string WarehouseChanged = "erp-inventory.warehouse-changed.v1";
    public const string SettingsChanged = "erp-inventory.settings-changed.v1";
    public const string StockPosted = "erp-inventory.stock-posted.v1";

    /// <summary>MasterData's companies and items, to keep this module's copies.</summary>
    public const string CompanyChanged = "erp-masterdata.company-changed.v1";
    public const string ItemChanged = "erp-masterdata.item-changed.v1";

    /// <summary>The patterns this module handles (the manifest's <c>Subscriptions</c>).</summary>
    public static IReadOnlyList<string> Subscriptions { get; } = [CompanyChanged, ItemChanged, EntryPosted, PostingRejected];

    /// <summary>Finance's answers to this module's posting requests; the module's id is on the document of each.</summary>
    public const string EntryPosted = "erp-finance.entry-posted.v1";
    public const string PostingRejected = "erp-finance.posting-rejected.v1";
}

public sealed record WarehouseLocationChanged(string Code, string NameEn, string NameAr, bool IsActive);

public sealed record WarehouseChanged(
    string CompanyCode, string Code, string NameEn, string NameAr, bool IsActive, IReadOnlyList<WarehouseLocationChanged> Locations, int Version,
    string LedgerRole = "stock");

public sealed record SettingsChanged(string CompanyCode, bool AllowNegativeStock, int Version);

/// <summary>One move of a posted stock document: a quantity and a value, both negative when stock goes out.</summary>
public sealed record StockMoved(int LineNumber, string ItemCode, string WarehouseCode, string LocationCode, decimal Quantity, decimal Value);

/// <summary>
/// A stock document was posted (or reversed). The values are in the company's currency. Finance books them from here
/// (a later slice).
/// </summary>
/// <param name="Kind">"Receipt", "Issue", "Adjustment" or "Transfer".</param>
/// <param name="Reverses">For a reversal: the number of the document it undoes.</param>
public sealed record StockPosted(
    string CompanyCode, string Kind, string Number, DateOnly Date, string WarehouseCode, string? ToWarehouseCode, string? Reverses,
    IReadOnlyList<StockMoved> Moves);
