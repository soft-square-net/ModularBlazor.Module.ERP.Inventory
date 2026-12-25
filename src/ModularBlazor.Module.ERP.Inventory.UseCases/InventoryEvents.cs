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
    public const string OrderReceipt = "erp-inventory.order-receipt.v1";
    public const string OrderDelivery = "erp-inventory.order-delivery.v1";

    /// <summary>MasterData's companies and items, to keep this module's copies.</summary>
    public const string CompanyChanged = "erp-masterdata.company-changed.v1";
    public const string ItemChanged = "erp-masterdata.item-changed.v1";

    /// <summary>Purchasing's orders and its over-receipt tolerance, to receive goods against them.</summary>
    public const string PurchasingOrderChanged = "erp-purchasing.order-changed.v1";
    public const string PurchasingSettingsChanged = "erp-purchasing.settings-changed.v1";

    /// <summary>Sales' orders, to deliver goods against them.</summary>
    public const string SalesOrderChanged = "erp-sales.order-changed.v1";

    /// <summary>Manufacturing's requests to move stock for a work order, and this module's answer to each.</summary>
    public const string ProductionIssueRequested = "erp-manufacturing.issue-requested.v1";
    public const string ProductionReceiptRequested = "erp-manufacturing.receipt-requested.v1";
    public const string ProductionAnswered = "erp-inventory.production-answered.v1";

    /// <summary>The patterns this module handles (the manifest's <c>Subscriptions</c>).</summary>
    public static IReadOnlyList<string> Subscriptions { get; } = [CompanyChanged, ItemChanged, PurchasingOrderChanged, PurchasingSettingsChanged, SalesOrderChanged, ProductionIssueRequested, ProductionReceiptRequested, EntryPosted, PostingRejected];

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

/// <summary>This module's copy of <c>erp-purchasing.order-changed.v1</c> (Purchasing's lines, with what was received).</summary>
public sealed record PurchasingOrderLine(int LineNumber, string ItemCode, string? Description, decimal Quantity, decimal UnitPrice, decimal ReceivedQuantity);

public sealed record PurchasingOrderChanged(
    string CompanyCode, string Number, int Revision, string Status, string SupplierCode, string Currency, DateOnly OrderDate, DateOnly? ExpectedDate,
    decimal Total, IReadOnlyList<PurchasingOrderLine> Lines, int Version);

/// <summary>This module's copy of <c>erp-purchasing.settings-changed.v1</c>.</summary>
public sealed record PurchasingSettingsChanged(string CompanyCode, decimal OverReceiptPercent, decimal? DefaultApprovalLimit, int Version);

/// <summary>This module's copy of <c>erp-sales.order-changed.v1</c> (Sales' lines, with what was delivered).</summary>
public sealed record SalesOrderLineChanged(int LineNumber, string ItemCode, string? Description, decimal Quantity, decimal UnitPrice, decimal DeliveredQuantity = 0m, decimal InvoicedQuantity = 0m);

public sealed record SalesOrderChanged(
    string CompanyCode, string Number, int Revision, string Status, string CustomerCode, string Currency, DateOnly OrderDate, DateOnly? PromisedDate,
    decimal Total, IReadOnlyList<SalesOrderLineChanged> Lines, int Version);

public sealed record OrderReceiptLine(int OrderLine, string ItemCode, decimal Quantity, decimal UnitPrice);

/// <summary>
/// <c>erp-inventory.order-receipt.v1</c>: goods were received against a Purchasing order, or (negative quantities, with
/// <paramref name="Reverses"/>) a receipt was reversed.
/// </summary>
public sealed record OrderReceiptPosted(string CompanyCode, string OrderNumber, string DocumentNumber, string? Reverses, IReadOnlyList<OrderReceiptLine> Lines);

public sealed record OrderDeliveryLine(int OrderLine, string ItemCode, decimal Quantity, decimal UnitCost);

/// <summary>
/// <c>erp-inventory.order-delivery.v1</c>: goods were delivered against a Sales order, or (negative quantities, with
/// <paramref name="Reverses"/>) a delivery was reversed. <c>UnitCost</c> is what the stock went out at.
/// </summary>
public sealed record OrderDeliveryPosted(string CompanyCode, string OrderNumber, string DocumentNumber, string? Reverses, IReadOnlyList<OrderDeliveryLine> Lines);

/// <summary>One component Manufacturing wants taken out for a work order. A batch or serial numbers may be named; otherwise the batches that expire first and the oldest serial numbers go.</summary>
public sealed record ProductionIssueLine(string ItemCode, decimal Quantity, string? Batch = null, string? Serials = null);

/// <summary><c>erp-manufacturing.issue-requested.v1</c>: take these components out of the warehouse for the work order, at the average cost.</summary>
public sealed record ProductionIssueRequested(string CompanyCode, string RequestId, string OrderNumber, string WarehouseCode, DateOnly Date, IReadOnlyList<ProductionIssueLine> Lines);

/// <summary>The finished goods Manufacturing wants received, at a unit cost it worked out. A tracked item names its batch (with expiry) or serial numbers.</summary>
public sealed record ProductionReceiptLine(string ItemCode, decimal Quantity, decimal UnitCost, string? Batch = null, DateOnly? Expiry = null, string? Serials = null);

/// <summary><c>erp-manufacturing.receipt-requested.v1</c>: receive these finished goods into the warehouse for the work order.</summary>
public sealed record ProductionReceiptRequested(string CompanyCode, string RequestId, string OrderNumber, string WarehouseCode, DateOnly Date, IReadOnlyList<ProductionReceiptLine> Lines);

/// <summary>What one move was worth, as a positive number (an issue's moves are taken out, a receipt's come in). <c>Lot</c> is the batch or serial number, empty for an untracked item.</summary>
public sealed record ProductionMoved(string ItemCode, string Lot, decimal Quantity, decimal Value);

/// <summary>
/// <c>erp-inventory.production-answered.v1</c>: the answer to a request, once per request (sent again if the request comes again).
/// <c>Posted</c> false means refused, with the reason in English, and nothing moved.
/// </summary>
public sealed record ProductionAnswered(
    string CompanyCode, string RequestId, string OrderNumber, string Kind, bool Posted, string? DocumentNumber, string? Reason, IReadOnlyList<ProductionMoved> Moves);
