using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

public sealed record OrderLineView(int LineNumber, string ItemCode, decimal Quantity, decimal UnitPrice, decimal ReceivedQuantity, decimal Remaining);

public sealed record OrderSummary(string Number, int Revision, string Status, string SupplierCode, string Currency);

public sealed record OrderView(
    string Number, int Revision, string Status, string SupplierCode, string Currency, decimal TolerancePercent, IReadOnlyList<OrderLineView> Lines)
{
    public static OrderView From(OrderCopy o, decimal tolerance) => new(
        o.Number, o.Revision, o.Status, o.SupplierCode, o.Currency, tolerance,
        [.. o.Lines.OrderBy(l => l.LineNumber).Select(l => new OrderLineView(l.LineNumber, l.ItemCode, l.Quantity, l.UnitPrice, l.ReceivedQuantity, OrderReceipts.Remaining(l, tolerance)))]);
}

/// <summary>The orders a receipt can name, for a company (and a supplier).</summary>
public sealed record ListReceivableOrdersQuery(string Company, string? Supplier) : IQuery<Result<IReadOnlyList<OrderSummary>>>;

public sealed class ListReceivableOrdersHandler(IReadRepository<OrderCopy> orders) : IQueryHandler<ListReceivableOrdersQuery, Result<IReadOnlyList<OrderSummary>>>
{
    public async ValueTask<Result<IReadOnlyList<OrderSummary>>> Handle(ListReceivableOrdersQuery query, CancellationToken ct)
    {
        var supplier = string.IsNullOrWhiteSpace(query.Supplier) ? null : query.Supplier.Trim().ToUpperInvariant();
        var list = await orders.ListAsync(new ReceivableOrdersSpec(query.Company.Trim().ToUpperInvariant(), supplier), ct);
        return Result<IReadOnlyList<OrderSummary>>.Success([.. list.Select(o => new OrderSummary(o.Number, o.Revision, o.Status, o.SupplierCode, o.Currency))]);
    }
}

/// <summary>One order with what is still to receive on each line (the tolerance counted).</summary>
public sealed record GetOrderQuery(string Company, string Number) : IQuery<Result<OrderView>>;

public sealed class GetOrderHandler(IReadRepository<OrderCopy> orders, IReadRepository<OrderTolerance> tolerances) : IQueryHandler<GetOrderQuery, Result<OrderView>>
{
    public async ValueTask<Result<OrderView>> Handle(GetOrderQuery query, CancellationToken ct)
    {
        var company = query.Company.Trim().ToUpperInvariant();
        if (await orders.FirstOrDefaultAsync(new OrderCopyByNumberSpec(company, query.Number.Trim().ToUpperInvariant()), ct) is not { } order)
            return Result<OrderView>.NotFound("There is no such order. Orders arrive when Purchasing approves them.");
        return OrderView.From(order, await OrderReceipts.ToleranceAsync(tolerances, company, ct));
    }
}

/// <summary>The rules for goods received against an order.</summary>
public static class OrderReceipts
{
    public static async Task<decimal> ToleranceAsync(IReadRepository<OrderTolerance> tolerances, string company, CancellationToken ct) =>
        (await tolerances.FirstOrDefaultAsync(new OrderToleranceSpec(company), ct))?.Percent ?? 0m;

    /// <summary>What can still come in on a line: the ordered quantity plus the tolerance, less what was received; never below zero.</summary>
    public static decimal Remaining(OrderLineCopy line, decimal tolerancePercent) =>
        Math.Max(decimal.Round(line.Quantity * (1 + tolerancePercent / 100m) - line.ReceivedQuantity, 4), 0m);

    /// <summary>The lines of a receipt with the order's price as their cost; a line that names no order line keeps what it had, so the check can name the problem.</summary>
    public static IReadOnlyList<StockLineInput> WithPrices(IReadOnlyList<StockLineInput> lines, OrderCopy order) =>
        [.. lines.Select(l => order.Lines.FirstOrDefault(o => o.LineNumber == l.OrderLine) is { } line ? l with { UnitCost = line.UnitPrice } : l with { UnitCost = l.UnitCost ?? 0m })];

    /// <summary>Why this draft receipt cannot be posted against the order, or null.</summary>
    public static string? Check(StockDocument document, OrderCopy order, decimal tolerancePercent)
    {
        if (!order.IsReceivable) return $"The order {order.Number} is {order.Status.ToLowerInvariant()}, so goods cannot be received against it.";
        foreach (var line in document.Lines)
        {
            string Line(string what) => $"Line {line.LineNumber}: {what}";
            if (order.Lines.FirstOrDefault(o => o.LineNumber == line.OrderLine) is not { } ordered)
                return Line($"the order {order.Number} has no line {line.OrderLine}.");
            if (ordered.ItemCode != line.ItemCode) return Line($"order line {ordered.LineNumber} is for {ordered.ItemCode}, not {line.ItemCode}.");
            if (line.UnitCost != ordered.UnitPrice) return Line($"the cost is the order's price, {ordered.UnitPrice:0.######}.");
        }
        foreach (var group in document.Lines.GroupBy(l => l.OrderLine))
        {
            var ordered = order.Lines.First(o => o.LineNumber == group.Key);
            var quantity = group.Sum(l => l.Quantity);
            var remaining = Remaining(ordered, tolerancePercent);
            if (quantity > remaining)
                return $"Order line {ordered.LineNumber} ({ordered.ItemCode}) has {remaining:0.####} left to receive" +
                       (tolerancePercent > 0 ? $", with the company's {tolerancePercent:0.##}% tolerance" : "") + $"; the receipt has {quantity:0.####}.";
        }
        return null;
    }

    /// <summary>The event for Purchasing: what the document received, or (a reversal) took back, as signed quantities.</summary>
    public static void Publish(IIntegrationEvents events, StockDocument document, string number, string? reverses)
    {
        var sign = document.IsReversal ? -1m : 1m;
        events.Publish(
            InventoryEvents.OrderReceipt,
            new OrderReceiptPosted(document.CompanyCode, document.OrderNumber!, number, reverses,
                [.. document.Lines.Select(l => new OrderReceiptLine(l.OrderLine!.Value, l.ItemCode, sign * l.Quantity, l.UnitCost ?? 0m))]),
            $"order-receipt:{document.CompanyCode}:{number}");
    }

    /// <summary>The same movement on this module's copy of the order.</summary>
    public static void Apply(OrderCopy order, StockDocument document)
    {
        var sign = document.IsReversal ? -1m : 1m;
        foreach (var line in document.Lines) order.Receive(line.OrderLine!.Value, sign * line.Quantity);
    }
}

/// <summary>Keeps an order Purchasing changed. The platform saves with the inbox row, so it never saves.</summary>
public sealed class OrderChangedHandler(IRepository<OrderCopy> copies) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var order = envelope.DataAs<PurchasingOrderChanged>();
        var company = order.CompanyCode.Trim().ToUpperInvariant();
        var lines = order.Lines.Select(l => (l.LineNumber, l.ItemCode, l.Quantity, l.UnitPrice, l.ReceivedQuantity)).ToList();
        if (await copies.FirstOrDefaultAsync(new OrderCopyByNumberSpec(company, order.Number), ct) is { } copy)
            copy.Apply(order.Revision, order.Status, order.SupplierCode, order.Currency, lines, order.Version);
        else
            await copies.AddAsync(OrderCopy.Create(company, order.Number, order.Revision, order.Status, order.SupplierCode, order.Currency, lines, order.Version), ct);
    }
}

/// <summary>Keeps Purchasing's over-receipt tolerance for a company.</summary>
public sealed class PurchasingSettingsChangedHandler(IRepository<OrderTolerance> copies) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var settings = envelope.DataAs<PurchasingSettingsChanged>();
        var company = settings.CompanyCode.Trim().ToUpperInvariant();
        if (await copies.FirstOrDefaultAsync(new OrderToleranceSpec(company), ct) is { } copy)
            copy.Apply(settings.OverReceiptPercent, settings.Version);
        else
            await copies.AddAsync(OrderTolerance.Create(company, settings.OverReceiptPercent, settings.Version), ct);
    }
}
