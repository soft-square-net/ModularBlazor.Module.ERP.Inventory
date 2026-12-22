namespace ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;

public sealed class SalesOrderLineCopy
{
    private SalesOrderLineCopy() { } // EF Core

    internal SalesOrderLineCopy(int lineNumber, string itemCode, decimal quantity, decimal delivered) =>
        (LineNumber, ItemCode, Quantity, DeliveredQuantity) = (lineNumber, itemCode, quantity, delivered);

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public string ItemCode { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal DeliveredQuantity { get; private set; }

    /// <summary>What Finance invoiced on the line, as Sales last told. Goods that were invoiced are not taken back until a credit note covers them.</summary>
    public decimal InvoicedQuantity { get; private set; }

    /// <summary>What the delivered goods cost when they went out (the value Inventory moved); a customer return takes goods back at the average of it.</summary>
    public decimal DeliveredValue { get; private set; }

    /// <summary>What a unit that went out cost, on average; 0 when nothing is out or the cost is not known.</summary>
    public decimal AverageCost => DeliveredQuantity > 0 && DeliveredValue > 0 ? decimal.Round(DeliveredValue / DeliveredQuantity, 6) : 0m;

    internal void Deliver(decimal quantity, decimal value)
    {
        DeliveredQuantity += quantity;
        DeliveredValue = DeliveredQuantity <= 0 ? 0m : Math.Max(DeliveredValue + value, 0m);
    }

    internal void KeepValue(decimal value) => DeliveredValue = DeliveredQuantity > 0 ? value : 0m;

    internal void SetInvoiced(decimal quantity) => InvoicedQuantity = quantity;

    internal void SetDelivered(decimal quantity) => DeliveredQuantity = quantity;
}

/// <summary>
/// What Inventory keeps of a Sales order: enough to deliver goods against it. Sales owns the order; this copy follows its
/// <c>erp-sales.order-changed.v1</c> events. A delivery posted here moves the delivered quantity on the copy at once (Sales'
/// next event carries the same total), so two deliveries in a row see each other. Prices stay with Sales: stock goes out at cost.
/// </summary>
public sealed class SalesOrderCopy : AggregateRoot<int>, ITenantOwned
{
    private readonly List<SalesOrderLineCopy> _lines = [];

    private SalesOrderCopy() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Number { get; private set; } = "";
    public int Revision { get; private set; }
    public string Status { get; private set; } = "";
    public string CustomerCode { get; private set; } = "";
    public int SourceVersion { get; private set; }
    public IReadOnlyList<SalesOrderLineCopy> Lines => _lines;

    /// <summary>Goods go out against an approved order, and (as Purchasing's receipts do) against the last approved lines of one that is being revised.</summary>
    public bool IsDeliverable => Status == "Approved" || (Revision > 0 && Status is "Draft" or "Submitted");

    public static SalesOrderCopy Create(string company, string number, int revision, string status, string customer, IEnumerable<(int Line, string Item, decimal Quantity, decimal Delivered)> lines, int version,
        IReadOnlyDictionary<int, decimal>? invoiced = null)
    {
        var copy = new SalesOrderCopy { CompanyCode = company, Number = number };
        copy.Set(revision, status, customer, lines, version, invoiced);
        return copy;
    }

    /// <summary>Events can arrive out of order: an older version changes nothing.</summary>
    public void Apply(int revision, string status, string customer, IEnumerable<(int Line, string Item, decimal Quantity, decimal Delivered)> lines, int version,
        IReadOnlyDictionary<int, decimal>? invoiced = null)
    {
        if (version <= SourceVersion) return;
        var incoming = lines.ToList();
        if (revision > 0 && status is "Draft" or "Submitted" && _lines.Count > 0)
        {
            // Being revised: goods still go out against the last approved lines; only what Sales counted as delivered follows.
            (Revision, Status, SourceVersion) = (revision, status, version);
            foreach (var line in _lines)
                if (incoming.FirstOrDefault(l => l.Line == line.LineNumber) is { Line: > 0 } l)
                {
                    line.SetDelivered(l.Delivered);
                    line.SetInvoiced(invoiced?.GetValueOrDefault(l.Line) ?? 0m);
                }
            return;
        }
        Set(revision, status, customer, incoming, version, invoiced);
    }

    /// <summary>A delivery (or, negative, its reversal) was posted here.</summary>
    public void Deliver(int lineNumber, decimal quantity, decimal value = 0m) => _lines.FirstOrDefault(l => l.LineNumber == lineNumber)?.Deliver(quantity, value);

    private void Set(int revision, string status, string customer, IEnumerable<(int Line, string Item, decimal Quantity, decimal Delivered)> lines, int version,
        IReadOnlyDictionary<int, decimal>? invoiced = null)
    {
        (Revision, Status, CustomerCode, SourceVersion) = (revision, status, customer, version);
        var values = _lines.ToDictionary(l => l.LineNumber, l => l.DeliveredValue);
        _lines.Clear();
        _lines.AddRange(lines.Select(l =>
        {
            var line = new SalesOrderLineCopy(l.Line, l.Item, l.Quantity, l.Delivered);
            line.SetInvoiced(invoiced?.GetValueOrDefault(l.Line) ?? 0m);
            line.KeepValue(values.GetValueOrDefault(l.Line));
            return line;
        }));
    }
}

public sealed class SalesOrderCopyByNumberSpec : SingleResultSpecification<SalesOrderCopy>
{
    public SalesOrderCopyByNumberSpec(string company, string number) => Query.Where(o => o.CompanyCode == company && o.Number == number);
}

/// <summary>The orders with goods delivered (what a customer can send back), in any status, by number, untracked.</summary>
public sealed class ReturnableSalesOrdersSpec : Specification<SalesOrderCopy>
{
    public ReturnableSalesOrdersSpec(string company, string? customer)
    {
        Query.Where(o => o.CompanyCode == company && o.Lines.Any(l => l.DeliveredQuantity > 0));
        if (!string.IsNullOrWhiteSpace(customer)) Query.Where(o => o.CustomerCode == customer);
        Query.OrderBy(o => o.Number).AsNoTracking();
    }
}

/// <summary>The orders goods can be delivered against, by number, untracked.</summary>
public sealed class DeliverableSalesOrdersSpec : Specification<SalesOrderCopy>
{
    public DeliverableSalesOrdersSpec(string company, string? customer)
    {
        Query.Where(o => o.CompanyCode == company && (o.Status == "Approved" || (o.Revision > 0 && (o.Status == "Draft" || o.Status == "Submitted"))));
        if (!string.IsNullOrWhiteSpace(customer)) Query.Where(o => o.CustomerCode == customer);
        Query.OrderBy(o => o.Number).AsNoTracking();
    }
}
