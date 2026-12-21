namespace ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;

public sealed class OrderLineCopy
{
    private OrderLineCopy() { } // EF Core

    internal OrderLineCopy(int lineNumber, string itemCode, decimal quantity, decimal unitPrice, decimal received) =>
        (LineNumber, ItemCode, Quantity, UnitPrice, ReceivedQuantity) = (lineNumber, itemCode, quantity, unitPrice, received);

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public string ItemCode { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal ReceivedQuantity { get; private set; }

    internal void Receive(decimal quantity) => ReceivedQuantity += quantity;

    internal void SetReceived(decimal quantity) => ReceivedQuantity = quantity;
}

/// <summary>
/// What Inventory keeps of a Purchasing order: enough to receive goods against it. Purchasing owns the order; this copy
/// follows its <c>erp-purchasing.order-changed.v1</c> events. A receipt posted here moves the received quantity on the
/// copy at once (Purchasing's next event carries the same total), so two receipts in a row see each other.
/// </summary>
public sealed class OrderCopy : AggregateRoot<int>, ITenantOwned
{
    public const int NumberMaxLength = 40;

    private readonly List<OrderLineCopy> _lines = [];

    private OrderCopy() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Number { get; private set; } = "";
    public int Revision { get; private set; }
    public string Status { get; private set; } = "";
    public string SupplierCode { get; private set; } = "";
    public string Currency { get; private set; } = "";
    public int SourceVersion { get; private set; }
    public IReadOnlyList<OrderLineCopy> Lines => _lines;

    /// <summary>
    /// Goods are received against an approved order, a partly received or received one (within the tolerance), and, as the
    /// company chose, against the last approved lines of an order that is being revised.
    /// </summary>
    public bool IsReceivable => Status is "Approved" or "PartlyReceived" or "Received" || (Revision > 0 && Status is "Draft" or "Submitted");

    public static OrderCopy Create(
        string company, string number, int revision, string status, string supplier, string currency, IEnumerable<(int Line, string Item, decimal Quantity, decimal Price, decimal Received)> lines, int version)
    {
        var copy = new OrderCopy { CompanyCode = company, Number = number };
        copy.Set(revision, status, supplier, currency, lines, version);
        return copy;
    }

    /// <summary>Events can arrive out of order: an older version changes nothing.</summary>
    public void Apply(int revision, string status, string supplier, string currency, IEnumerable<(int Line, string Item, decimal Quantity, decimal Price, decimal Received)> lines, int version)
    {
        if (version <= SourceVersion) return;
        var incoming = lines.ToList();
        if (revision > 0 && status is "Draft" or "Submitted" && _lines.Count > 0)
        {
            // Being revised: goods are still received against the last approved lines, so keep them (and the quantities and
            // prices they were ordered with); only what Purchasing counted as received follows.
            (Revision, Status, SourceVersion) = (revision, status, version);
            foreach (var line in _lines)
                if (incoming.FirstOrDefault(l => l.Line == line.LineNumber) is { Line: > 0 } l) line.SetReceived(l.Received);
            return;
        }
        Set(revision, status, supplier, currency, incoming, version);
    }

    /// <summary>A receipt (or, negative, its reversal) was posted here.</summary>
    public void Receive(int lineNumber, decimal quantity) => _lines.FirstOrDefault(l => l.LineNumber == lineNumber)?.Receive(quantity);

    private void Set(int revision, string status, string supplier, string currency, IEnumerable<(int Line, string Item, decimal Quantity, decimal Price, decimal Received)> lines, int version)
    {
        (Revision, Status, SupplierCode, Currency, SourceVersion) = (revision, status, supplier, currency, version);
        _lines.Clear();
        _lines.AddRange(lines.Select(l => new OrderLineCopy(l.Line, l.Item, l.Quantity, l.Price, l.Received)));
    }
}

/// <summary>Purchasing's over-receipt tolerance for a company (a percent of the ordered quantity).</summary>
public sealed class OrderTolerance : AggregateRoot<int>, ITenantOwned
{
    private OrderTolerance() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public decimal Percent { get; private set; }
    public int SourceVersion { get; private set; }

    public static OrderTolerance Create(string company, decimal percent, int version) => new() { CompanyCode = company, Percent = percent, SourceVersion = version };

    public void Apply(decimal percent, int version)
    {
        if (version <= SourceVersion) return;
        (Percent, SourceVersion) = (percent, version);
    }
}

public sealed class OrderCopyByNumberSpec : SingleResultSpecification<OrderCopy>
{
    public OrderCopyByNumberSpec(string company, string number) => Query.Where(o => o.CompanyCode == company && o.Number == number);
}

/// <summary>The orders goods can be received against, newest number last, untracked.</summary>
public sealed class ReceivableOrdersSpec : Specification<OrderCopy>
{
    public ReceivableOrdersSpec(string company, string? supplier)
    {
        Query.Where(o => o.CompanyCode == company
            && (o.Status == "Approved" || o.Status == "PartlyReceived" || o.Status == "Received" || (o.Revision > 0 && (o.Status == "Draft" || o.Status == "Submitted"))));
        if (!string.IsNullOrWhiteSpace(supplier)) Query.Where(o => o.SupplierCode == supplier);
        Query.OrderBy(o => o.Number).AsNoTracking();
    }
}

public sealed class OrderToleranceSpec : SingleResultSpecification<OrderTolerance>
{
    public OrderToleranceSpec(string company) => Query.Where(t => t.CompanyCode == company);
}
