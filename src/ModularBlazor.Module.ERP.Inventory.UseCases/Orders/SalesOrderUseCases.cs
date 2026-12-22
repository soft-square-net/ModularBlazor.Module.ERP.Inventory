using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

public sealed record SalesOrderLineView(int LineNumber, string ItemCode, decimal Quantity, decimal DeliveredQuantity, decimal Remaining);

public sealed record SalesOrderSummary(string Number, int Revision, string Status, string CustomerCode);

public sealed record SalesOrderView(string Number, int Revision, string Status, string CustomerCode, IReadOnlyList<SalesOrderLineView> Lines)
{
    public static SalesOrderView From(SalesOrderCopy o) => new(
        o.Number, o.Revision, o.Status, o.CustomerCode,
        [.. o.Lines.OrderBy(l => l.LineNumber).Select(l => new SalesOrderLineView(l.LineNumber, l.ItemCode, l.Quantity, l.DeliveredQuantity, OrderDeliveries.Remaining(l)))]);
}

/// <summary>The Sales orders a delivery can name, for a company (and a customer).</summary>
public sealed record ListDeliverableOrdersQuery(string Company, string? Customer) : IQuery<Result<IReadOnlyList<SalesOrderSummary>>>;

public sealed class ListDeliverableOrdersHandler(IReadRepository<SalesOrderCopy> orders) : IQueryHandler<ListDeliverableOrdersQuery, Result<IReadOnlyList<SalesOrderSummary>>>
{
    public async ValueTask<Result<IReadOnlyList<SalesOrderSummary>>> Handle(ListDeliverableOrdersQuery query, CancellationToken ct)
    {
        var customer = string.IsNullOrWhiteSpace(query.Customer) ? null : query.Customer.Trim().ToUpperInvariant();
        var list = await orders.ListAsync(new DeliverableSalesOrdersSpec(query.Company.Trim().ToUpperInvariant(), customer), ct);
        return Result<IReadOnlyList<SalesOrderSummary>>.Success([.. list.Select(o => new SalesOrderSummary(o.Number, o.Revision, o.Status, o.CustomerCode))]);
    }
}

/// <summary>One Sales order with what is still to deliver on each line.</summary>
public sealed record GetSalesOrderQuery(string Company, string Number) : IQuery<Result<SalesOrderView>>;

public sealed class GetSalesOrderHandler(IReadRepository<SalesOrderCopy> orders) : IQueryHandler<GetSalesOrderQuery, Result<SalesOrderView>>
{
    public async ValueTask<Result<SalesOrderView>> Handle(GetSalesOrderQuery query, CancellationToken ct) =>
        await orders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(query.Company.Trim().ToUpperInvariant(), query.Number.Trim().ToUpperInvariant()), ct) is { } order
            ? SalesOrderView.From(order)
            : Result<SalesOrderView>.NotFound("There is no such order. Orders arrive when Sales approves them.");
}

/// <summary>The rules for goods delivered against a Sales order.</summary>
public static class OrderDeliveries
{
    /// <summary>What can still go out on a line: the ordered quantity less what was delivered; never below zero. There is no tolerance.</summary>
    public static decimal Remaining(SalesOrderLineCopy line) => Math.Max(line.Quantity - line.DeliveredQuantity, 0m);

    /// <summary>Why this draft issue cannot be posted against the order, or null.</summary>
    public static string? Check(StockDocument document, SalesOrderCopy order)
    {
        if (!order.IsDeliverable) return $"The order {order.Number} is {order.Status.ToLowerInvariant()}, so goods cannot be delivered against it.";
        foreach (var line in document.Lines)
        {
            if (order.Lines.FirstOrDefault(o => o.LineNumber == line.OrderLine) is not { } ordered)
                return $"Line {line.LineNumber}: the order {order.Number} has no line {line.OrderLine}.";
            if (ordered.ItemCode != line.ItemCode) return $"Line {line.LineNumber}: order line {ordered.LineNumber} is for {ordered.ItemCode}, not {line.ItemCode}.";
        }
        foreach (var group in document.Lines.GroupBy(l => l.OrderLine))
        {
            var ordered = order.Lines.First(o => o.LineNumber == group.Key);
            var quantity = group.Sum(l => l.Quantity);
            if (quantity > Remaining(ordered))
                return $"Order line {ordered.LineNumber} ({ordered.ItemCode}) has {Remaining(ordered):0.####} left to deliver; the delivery has {quantity:0.####}.";
        }
        return null;
    }

    /// <summary>
    /// Why this reversal of a delivery cannot be posted, or null: taking the goods back must not leave goods invoiced that are not
    /// delivered. A credit note (Finance) covers them first.
    /// </summary>
    public static string? CheckReversal(StockDocument original, SalesOrderCopy order)
    {
        foreach (var group in original.Lines.Where(l => l.OrderLine is not null).GroupBy(l => l.OrderLine!.Value))
        {
            if (order.Lines.FirstOrDefault(o => o.LineNumber == group.Key) is not { } line) continue;
            var after = line.DeliveredQuantity - group.Sum(l => l.Quantity);
            if (after < line.InvoicedQuantity)
                return $"Order line {line.LineNumber} ({line.ItemCode}) has {line.InvoicedQuantity:0.####} invoiced; taking back {group.Sum(l => l.Quantity):0.####} would leave {Math.Max(after, 0m):0.####} delivered. Credit the invoice first.";
        }
        return null;
    }

    /// <summary>The event for Sales: what the document delivered, or (a reversal) took back, as signed quantities, with the cost the stock went out at.</summary>
    public static void Publish(IIntegrationEvents events, StockDocument document, string number, string? reverses)
    {
        var sign = document.IsReversal ? -1m : 1m;
        events.Publish(
            InventoryEvents.OrderDelivery,
            new OrderDeliveryPosted(document.CompanyCode, document.OrderNumber!, number, reverses,
                [.. document.Lines.Select(l => new OrderDeliveryLine(l.OrderLine!.Value, l.ItemCode, sign * l.Quantity, l.Quantity == 0 ? 0m : decimal.Round(Math.Abs(l.PostedValue ?? 0m) / l.Quantity, 6)))]),
            $"order-delivery:{document.CompanyCode}:{number}");
    }

    /// <summary>The same movement on this module's copy of the order.</summary>
    public static void Apply(SalesOrderCopy order, StockDocument document)
    {
        var sign = document.IsReversal ? -1m : 1m;
        foreach (var line in document.Lines) order.Deliver(line.OrderLine!.Value, sign * line.Quantity);
    }
}

/// <summary>Keeps a Sales order that Sales changed. The platform saves with the inbox row, so it never saves.</summary>
public sealed class SalesOrderChangedHandler(IRepository<SalesOrderCopy> copies) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var order = envelope.DataAs<SalesOrderChanged>();
        var company = order.CompanyCode.Trim().ToUpperInvariant();
        var lines = order.Lines.Select(l => (l.LineNumber, l.ItemCode, l.Quantity, l.DeliveredQuantity)).ToList();
        var invoiced = order.Lines.ToDictionary(l => l.LineNumber, l => l.InvoicedQuantity);
        if (await copies.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(company, order.Number), ct) is { } copy)
            copy.Apply(order.Revision, order.Status, order.CustomerCode, lines, order.Version, invoiced);
        else
            await copies.AddAsync(SalesOrderCopy.Create(company, order.Number, order.Revision, order.Status, order.CustomerCode, lines, order.Version, invoiced), ct);
    }
}
