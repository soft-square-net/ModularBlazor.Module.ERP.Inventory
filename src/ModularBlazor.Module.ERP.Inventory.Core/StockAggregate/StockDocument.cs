using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;

namespace ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<StockKind>))]
public enum StockKind
{
    /// <summary>Stock comes in at a cost.</summary>
    Receipt = 1,

    /// <summary>Stock goes out at the average cost.</summary>
    Issue = 2,

    /// <summary>A count or a correction: a positive quantity adds stock, a negative one takes it out.</summary>
    Adjustment = 3,

    /// <summary>Stock goes from a location to another, in the warehouse or to another warehouse; its value goes with it.</summary>
    Transfer = 4
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<StockStatus>))]
public enum StockStatus
{
    Draft = 1,
    Posted = 2
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<LedgerStatus>))]
public enum LedgerStatus
{
    /// <summary>Nothing is sent to Finance: a draft, a document with no value to book, or one posted before the ledger was connected.</summary>
    None = 1,

    /// <summary>Sent to Finance; no answer yet.</summary>
    Pending = 2,

    /// <summary>Finance wrote the entry.</summary>
    Posted = 3,

    /// <summary>Finance refused (a closed period, a missing rule); it can be sent again.</summary>
    Rejected = 4
}

/// <summary>A line as it is typed. Quantities have up to 4 decimals, costs up to 6.</summary>
/// <param name="Location">Where it comes from, goes out of or is counted. A transfer's source.</param>
/// <param name="ToLocation">A transfer's target, in the document's other warehouse (or in the same one).</param>
/// <param name="Quantity">Above zero; for an adjustment, positive adds and negative takes out.</param>
/// <param name="UnitCost">A receipt's cost of one unit (needed). An adjustment that adds may give one; left out, it is added at the average cost.</param>
/// <param name="Batch">A batch-tracked item: the batch coming in (needed), or the batch to take; left out, an issue takes the batch that expires first.</param>
/// <param name="Expiry">The expiry date of a batch coming in; left out, it does not expire.</param>
/// <param name="OrderLine">On a receipt against an order: the order's line number the goods are for (needed then; the cost is the order's price).</param>
/// <param name="Serials">A serial-tracked item: the serial numbers, separated by commas, spaces or new lines, as many as the quantity (needed when stock comes in); left out on an issue, the oldest are taken.</param>
public sealed record StockLineInput(
    string? Item, string? Location, string? ToLocation, decimal? Quantity, decimal? UnitCost, string? Batch = null, DateOnly? Expiry = null, string? Serials = null, int? OrderLine = null);

public sealed class StockLine
{
    private StockLine() { } // EF Core

    internal StockLine(
        int number, string item, string location, string? toLocation, decimal quantity, decimal? unitCost, string? batch = null, DateOnly? expiry = null,
        string? serials = null, int? orderLine = null)
    {
        (LineNumber, ItemCode, LocationCode, ToLocationCode, Quantity, UnitCost) = (number, item, location, toLocation, quantity, unitCost);
        (BatchCode, ExpiryDate, Serials, OrderLine) = (batch, expiry, serials, orderLine);
    }

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public string ItemCode { get; private set; } = "";
    public string LocationCode { get; private set; } = "";
    public string? ToLocationCode { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal? UnitCost { get; private set; }

    /// <summary>The batch of a batch-tracked item (null: an issue takes the batch that expires first).</summary>
    public string? BatchCode { get; private set; }

    /// <summary>The expiry date of the batch that comes in.</summary>
    public DateOnly? ExpiryDate { get; private set; }

    /// <summary>The serial numbers of a serial-tracked item, one per row, in the order typed.</summary>
    public string? Serials { get; private set; }

    /// <summary>The line of the order this line receives (only on a receipt against an order).</summary>
    public int? OrderLine { get; private set; }

    public IReadOnlyList<string> SerialList => Serials is null ? [] : Serials.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>What the line moved, once posted: the value of the quantity that left or came in.</summary>
    public decimal? PostedValue { get; private set; }

    internal void Posted(decimal value) => PostedValue = value;
}

/// <summary>
/// A stock document of one warehouse: a receipt, an issue, an adjustment or a transfer, with its lines. A draft can be
/// changed and removed; posting it gives it its number and writes its moves, and after that nothing changes: a
/// mistake is corrected by reversing it, which is a posted document of its own that points back.
/// </summary>
public sealed class StockDocument : AggregateRoot<int>, ITenantOwned
{
    public const int MaxLines = 200;
    public const int TextMaxLength = 500;
    public const int NumberMaxLength = 40;
    public const int UserMaxLength = 200;
    public const int ReferenceMaxLength = 100;

    private readonly List<StockLine> _lines = [];

    private StockDocument() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public StockKind Kind { get; private set; }
    public StockStatus Status { get; private set; }
    public string? Number { get; private set; }
    public DateOnly Date { get; private set; }

    /// <summary>Where the stock is: for a transfer, where it comes from.</summary>
    public string WarehouseCode { get; private set; } = "";

    /// <summary>A transfer's target warehouse; the same warehouse for a move between its locations. Otherwise null.</summary>
    public string? ToWarehouseCode { get; private set; }

    public string? Reference { get; private set; }

    /// <summary>The order this document is against, if any: a receipt's Purchasing order, or an issue's Sales order (a delivery). Fixed when the document is made.</summary>
    public string? OrderNumber { get; private set; }

    /// <summary>A receipt whose order is a Sales order: the customer sent goods back. Fixed when the document is made.</summary>
    public bool CustomerReturn { get; private set; }

    /// <summary>The document is against a Sales order: a delivery (an issue) or a customer return (a receipt).</summary>
    /// <summary>The Manufacturing work order this document moves stock for: materials issued to it or finished goods received from it. Fixed when the document is made.</summary>
    public string? ProductionOrder { get; private set; }

    public bool IsProduction => ProductionOrder is not null;

    public bool AgainstSalesOrder => OrderNumber is not null && (Kind == StockKind.Issue || CustomerReturn);

    public string? Notes { get; private set; }

    /// <summary>For a reversal: the document it reverses.</summary>
    public int? ReversesId { get; private set; }

    public string? ReversesNumber { get; private set; }

    /// <summary>For a document that was reversed: the number of the reversal.</summary>
    public string? ReversedByNumber { get; private set; }

    /// <summary>Where the document's entry in Finance stands. The stock stands whatever the answer is.</summary>
    public LedgerStatus LedgerStatus { get; private set; } = LedgerStatus.None;

    /// <summary>
    /// How many times the document was sent to Finance; it is the version in the request. An answer about an older send
    /// is ignored, and a new send is not mistaken for a repeat of the refused one.
    /// </summary>
    public int LedgerAttempt { get; private set; }

    /// <summary>Finance's entry number, once booked.</summary>
    public string? LedgerEntry { get; private set; }

    /// <summary>Finance's stable code for a refusal, such as <c>period-closed</c>.</summary>
    public string? LedgerCode { get; private set; }

    /// <summary>Finance's reason for a refusal, in English.</summary>
    public string? LedgerReason { get; private set; }

    public string? CreatedBy { get; private set; }
    public string? PostedBy { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<StockLine> Lines => _lines;

    public bool IsReversal => ReversesId is not null;

    public static StockDocument Create(
        StockKind kind, string companyCode, string warehouseCode, string? toWarehouseCode, DateOnly date, string? reference, string? notes,
        IReadOnlyList<StockLineInput> lines, string? user, string? orderNumber = null, bool customerReturn = false, string? productionOrder = null)
    {
        if (!string.IsNullOrWhiteSpace(productionOrder) && (kind is not (StockKind.Receipt or StockKind.Issue) || !string.IsNullOrWhiteSpace(orderNumber)))
            throw new DomainException("A production document is a receipt or an issue, and is not against a Purchasing or Sales order.");
        if (!Enum.IsDefined(kind)) throw new DomainException("A stock document is a receipt, an issue, an adjustment or a transfer.");
        if (!string.IsNullOrWhiteSpace(orderNumber) && kind is not (StockKind.Receipt or StockKind.Issue))
            throw new DomainException("Only a receipt (a Purchasing order) or an issue (a Sales order) is made against an order.");
        if (customerReturn && (kind != StockKind.Receipt || string.IsNullOrWhiteSpace(orderNumber)))
            throw new DomainException("A customer return is a receipt against a Sales order.");
        var document = new StockDocument
        {
            CompanyCode = companyCode, Kind = kind, Status = StockStatus.Draft, CreatedBy = user, CustomerReturn = customerReturn,
            ProductionOrder = string.IsNullOrWhiteSpace(productionOrder) ? null : Rules.Code(productionOrder, NumberMaxLength),
            OrderNumber = string.IsNullOrWhiteSpace(orderNumber) ? null : Rules.Code(orderNumber, OrderCopy.NumberMaxLength)
        };
        document.Set(warehouseCode, toWarehouseCode, date, reference, notes, lines);
        return document;
    }

    /// <summary>The document that undoes <paramref name="original"/>: posted with its moves, so it is born with a number.</summary>
    public static StockDocument CreateReversal(StockDocument original, string number, DateOnly date, string? user, DateTimeOffset at)
    {
        var reversal = new StockDocument
        {
            CompanyCode = original.CompanyCode, Kind = original.Kind, Status = StockStatus.Posted, Number = number, Date = date,
            WarehouseCode = original.WarehouseCode, ToWarehouseCode = original.ToWarehouseCode, ReversesId = original.Id,
            ReversesNumber = original.Number, OrderNumber = original.OrderNumber, CustomerReturn = original.CustomerReturn, ProductionOrder = original.ProductionOrder, CreatedBy = user, PostedBy = user, PostedAt = at
        };
        reversal._lines.AddRange(original.Lines.OrderBy(l => l.LineNumber)
            .Select(l => new StockLine(l.LineNumber, l.ItemCode, l.LocationCode, l.ToLocationCode, l.Quantity, l.UnitCost, l.BatchCode, l.ExpiryDate, l.Serials, l.OrderLine)));
        return reversal;
    }

    public void Update(string warehouseCode, string? toWarehouseCode, DateOnly date, string? reference, string? notes, IReadOnlyList<StockLineInput> lines)
    {
        RequireStatus(StockStatus.Draft, "changed");
        Set(warehouseCode, toWarehouseCode, date, reference, notes, lines);
        Version++;
    }

    /// <param name="values">What each line moved, by line number.</param>
    public void Post(string number, string? user, DateTimeOffset at, IReadOnlyDictionary<int, decimal> values)
    {
        RequireStatus(StockStatus.Draft, "posted");
        foreach (var line in _lines) line.Posted(values.GetValueOrDefault(line.LineNumber));
        (Number, Status, PostedBy, PostedAt) = (number, StockStatus.Posted, user, at);
        Version++;
    }

    /// <summary>What a reversal writes in the lines: what each original line moved, by line number.</summary>
    public void PostedReversal(IReadOnlyDictionary<int, decimal> values)
    {
        foreach (var line in _lines) line.Posted(values.GetValueOrDefault(line.LineNumber));
    }

    public void MarkReversed(string reversalNumber)
    {
        RequireStatus(StockStatus.Posted, "reversed");
        if (IsReversal) throw new DomainException($"{Number} reverses another document and stays.");
        if (ReversedByNumber is not null) throw new DomainException($"{Number} was already reversed by {ReversedByNumber}.");
        ReversedByNumber = reversalNumber;
        Version++;
    }

    /// <summary>The document is being sent to Finance (again): the answer is awaited. Does not change <see cref="Version"/>.</summary>
    public void SendToLedger()
    {
        RequireStatus(StockStatus.Posted, "sent to Finance");
        LedgerAttempt++;
        (LedgerStatus, LedgerEntry, LedgerCode, LedgerReason) = (LedgerStatus.Pending, null, null, null);
    }

    /// <summary>Finance's answer to the send number <paramref name="attempt"/>. Returns false for an answer to an older send.</summary>
    public bool LedgerBooked(int attempt, string entryNumber)
    {
        if (attempt != LedgerAttempt) return false;
        (LedgerStatus, LedgerEntry, LedgerCode, LedgerReason) = (LedgerStatus.Posted, Limit(entryNumber, NumberMaxLength), null, null);
        return true;
    }

    public bool LedgerRefused(int attempt, string code, string reason)
    {
        if (attempt != LedgerAttempt || LedgerStatus == LedgerStatus.Posted) return false;
        (LedgerStatus, LedgerEntry, LedgerCode, LedgerReason) = (LedgerStatus.Rejected, null, Limit(code, 50), Limit(reason, TextMaxLength));
        return true;
    }

    private static string Limit(string text, int max) => text.Length <= max ? text : text[..max];

    public void RequireDraftToDelete()
    {
        if (Status != StockStatus.Draft) throw new DomainException($"{Number ?? "The document"} is not a draft and stays; reverse it to undo it.");
    }

    private void RequireStatus(StockStatus status, string what)
    {
        if (Status != status) throw new DomainException($"{Number ?? "The document"} is {Status.ToString().ToLowerInvariant()}, so it cannot be {what}.");
    }

    private void Set(string warehouseCode, string? toWarehouseCode, DateOnly date, string? reference, string? notes, IReadOnlyList<StockLineInput> lines)
    {
        if (date.Year is < 1900 or > 2200) throw new DomainException("Check the document's date.");
        if (lines.Count == 0) throw new DomainException("A document needs at least one line.");
        if (lines.Count > MaxLines) throw new DomainException($"A document is at most {MaxLines} lines.");

        var warehouse = Rules.Code(warehouseCode);
        string? target = null;
        if (Kind == StockKind.Transfer)
            target = Rules.Code(string.IsNullOrWhiteSpace(toWarehouseCode) ? warehouse : toWarehouseCode);
        else if (!string.IsNullOrWhiteSpace(toWarehouseCode))
            throw new DomainException("Only a transfer has a warehouse to send to.");

        var text = reference?.Trim() ?? "";
        var note = notes?.Trim() ?? "";
        if (text.Length > ReferenceMaxLength) throw new DomainException($"A reference is at most {ReferenceMaxLength} characters.");
        if (note.Length > TextMaxLength) throw new DomainException($"Notes are at most {TextMaxLength} characters.");

        var checkedLines = lines.Select((line, i) => Check(i + 1, line, warehouse, target)).ToList();

        (WarehouseCode, ToWarehouseCode, Date) = (warehouse, target, date);
        (Reference, Notes) = (text.Length == 0 ? null : text, note.Length == 0 ? null : note);
        _lines.Clear();
        _lines.AddRange(checkedLines);
    }

    private StockLine Check(int number, StockLineInput line, string warehouse, string? target)
    {
        DomainException Wrong(string what) => new($"Line {number}: {what}");

        string item, location;
        try
        {
            item = Rules.Code(line.Item, 30);
            location = Rules.Code(line.Location);
        }
        catch (DomainException)
        {
            throw Wrong("choose the item and the location.");
        }

        var quantity = line.Quantity ?? 0;
        if (quantity == 0) throw Wrong("the quantity is not zero.");
        if (Kind != StockKind.Adjustment && quantity < 0) throw Wrong("the quantity is above zero.");
        if (Math.Abs(quantity) > Rules.MaxAmount) throw Wrong("the quantity is too large.");
        if (decimal.Round(quantity, 4) != quantity) throw Wrong("a quantity has at most 4 decimals.");

        decimal? cost = line.UnitCost;
        switch (Kind)
        {
            case StockKind.Receipt:
                if (cost is null) throw Wrong("enter the cost of one unit.");
                break;
            case StockKind.Adjustment when quantity > 0:
                break;
            default:
                if (cost is not null) throw Wrong("a cost is only given for stock that comes in.");
                break;
        }
        if (cost is { } c)
        {
            if (c < 0) throw Wrong("the cost is not negative.");
            if (c > Rules.MaxAmount) throw Wrong("the cost is too large.");
            if (decimal.Round(c, 6) != c) throw Wrong("a cost has at most 6 decimals.");
            if (Rules.Money(Math.Abs(quantity) * c) > Rules.MaxAmount) throw Wrong("the value is too large.");
        }

        string? toLocation = null;
        if (Kind == StockKind.Transfer)
        {
            try { toLocation = Rules.Code(line.ToLocation); }
            catch (DomainException) { throw Wrong("choose the location it goes to."); }
            if (warehouse == target && toLocation == location) throw Wrong("it already is at that location.");
        }
        else if (!string.IsNullOrWhiteSpace(line.ToLocation))
        {
            throw Wrong("only a transfer has a location to go to.");
        }

        // Batch, expiry and serial numbers. Whether the item is tracked is checked against the item when the document is saved.
        string? batch = null, serials = null;
        DateOnly? expiry = line.Expiry;
        var adds = Kind == StockKind.Receipt || (Kind == StockKind.Adjustment && quantity > 0);
        try
        {
            if (!string.IsNullOrWhiteSpace(line.Batch)) batch = Rules.Lot(line.Batch);
            var list = Rules.SerialNumbers(line.Serials);
            if (list.Count > 0)
            {
                serials = string.Join('\n', list);
                if (serials.Length > Rules.SerialsMaxLength) throw new DomainException("The serial numbers are too long.");
            }
        }
        catch (DomainException e)
        {
            throw Wrong(e.Message);
        }
        if (OrderNumber is null && line.OrderLine is not null) throw Wrong("only a document against an order names an order line.");
        if (OrderNumber is not null && line.OrderLine is null or <= 0) throw Wrong("choose the order line it is for.");
        if (batch is not null && serials is not null) throw Wrong("an item has a batch or serial numbers, not both.");
        if (expiry is not null && (batch is null || !adds)) throw Wrong("an expiry date goes with the batch that comes in.");
        if (expiry is { Year: < 1900 or > 2300 }) throw Wrong("check the expiry date.");
        if (serials is not null && decimal.Truncate(Math.Abs(quantity)) != Math.Abs(quantity)) throw Wrong("serial numbers are counted in whole units.");
        if (serials is not null && Rules.SerialNumbers(serials).Count != decimal.ToInt32(Math.Abs(quantity)))
            throw Wrong($"{Rules.SerialNumbers(serials).Count} serial numbers for a quantity of {Math.Abs(quantity):0.####}; they are one each.");

        return new StockLine(number, item, location, toLocation, quantity, cost, batch, expiry, serials, line.OrderLine);
    }
}

/// <summary>One document of a company, tracked, with its lines.</summary>
public sealed class StockDocumentSpec : SingleResultSpecification<StockDocument>
{
    public StockDocumentSpec(string companyCode, int id) => Query.Where(d => d.CompanyCode == companyCode && d.Id == id);
}

/// <summary>A company's posted documents with an id above <paramref name="afterId"/>, oldest first: a page of a replay. Drafts never left the module and are not in it.</summary>
public sealed class PostedDocumentsAfterSpec : Specification<StockDocument>
{
    public PostedDocumentsAfterSpec(string companyCode, int afterId, int take) =>
        Query.Where(d => d.CompanyCode == companyCode && d.Status == StockStatus.Posted && d.Id > afterId).OrderBy(d => d.Id).Take(take).AsNoTracking();
}

/// <summary>A company's documents, newest first.</summary>
public sealed class StockDocumentPageSpec : Specification<StockDocument>
{
    public StockDocumentPageSpec(string companyCode, StockKind? kind, StockStatus? status, string? warehouseCode, int skip, int take) =>
        Query.Where(d => d.CompanyCode == companyCode && (kind == null || d.Kind == kind) && (status == null || d.Status == status)
                         && (warehouseCode == null || d.WarehouseCode == warehouseCode))
            .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id)
            .Skip(skip).Take(take)
            .AsNoTracking();
}

public sealed class StockDocumentCountSpec : Specification<StockDocument>
{
    public StockDocumentCountSpec(string companyCode, StockKind? kind, StockStatus? status, string? warehouseCode) =>
        Query.Where(d => d.CompanyCode == companyCode && (kind == null || d.Kind == kind) && (status == null || d.Status == status)
                         && (warehouseCode == null || d.WarehouseCode == warehouseCode));
}

/// <summary>The posted document that reverses another.</summary>
public sealed class ReversalOfSpec : SingleResultSpecification<StockDocument>
{
    public ReversalOfSpec(string companyCode, int originalId) => Query.Where(d => d.CompanyCode == companyCode && d.ReversesId == originalId);
}

/// <summary>The numbers of one kind of document in one year, per company. It only moves inside the transaction that saves the numbered document, so there are no gaps.</summary>
public sealed class StockCounter : AggregateRoot<int>, ITenantOwned
{
    private StockCounter() { } // EF Core

    public StockCounter(string companyCode, string documentType, int year) => (CompanyCode, DocumentType, Year) = (companyCode, documentType, year);

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string DocumentType { get; private set; } = "";
    public int Year { get; private set; }
    public int LastNumber { get; private set; }

    public static string Format(string prefix, int year, int number) => $"{prefix}-{year}-{number:000000}";
}

/// <summary>The kinds of document the module numbers, and their prefixes. A reversal is numbered on its own.</summary>
public static class StockDocumentTypes
{
    public const string Reversal = "reversal";

    /// <summary>A stock count's number (<c>CNT-2027-000001</c>).</summary>
    public const string Count = "count";

    public static string For(StockKind kind) => kind switch
    {
        StockKind.Receipt => "receipt",
        StockKind.Issue => "issue",
        StockKind.Adjustment => "adjustment",
        StockKind.Transfer => "transfer",
        _ => throw new DomainException("Unknown kind of stock document.")
    };

    public static string Prefix(string documentType) => documentType switch
    {
        "receipt" => "RCV",
        "issue" => "ISS",
        "adjustment" => "ADJ",
        "transfer" => "TRF",
        Count => "CNT",
        Reversal => "REV",
        _ => throw new DomainException("Unknown kind of stock document.")
    };
}
