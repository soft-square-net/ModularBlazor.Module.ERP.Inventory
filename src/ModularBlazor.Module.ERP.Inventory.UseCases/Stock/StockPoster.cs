using System.Globalization;
using ModularBlazor.Module.ERP.Inventory.Core;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

/// <summary>Why a document cannot be saved or posted: a conflict with what the company has.</summary>
public sealed record Refusal(string Message)
{
    public Result<T> ToResult<T>() => Result<T>.Conflict(Message);
}

/// <summary>
/// What a stock document asks of the company's warehouses and items, and what posting does to them. <see cref="CheckAsync"/>
/// only reads; <see cref="ApplyAsync"/> changes levels, balances and moves, and runs inside the posting transaction.
/// <para>An item's stock is kept per location, and for a tracked item per batch (with its expiry date) or serial number:
/// stock in names them, stock out names them or takes the batches that expire first (expired ones never, unless named
/// in an adjustment) or the oldest serial numbers.</para>
/// </summary>
public sealed class StockPoster(
    IReadRepository<ItemCopy> items, IReadRepository<Warehouse> warehouses, IReadRepository<StockBalance> balances, IStockStore store,
    IReadRepository<OrderCopy> orders, IReadRepository<OrderTolerance> tolerances, IReadRepository<SalesOrderCopy> salesOrders)
{
    /// <summary>One batch or serial number a line moves, with its quantity and value (positive).</summary>
    private sealed record Pick(string Lot, DateOnly? Expiry, decimal Quantity, decimal Value);

    /// <summary>The levels a document touches: the item in the warehouse stock leaves and in the one it comes into.</summary>
    public static HashSet<LevelKey> LevelsOf(StockDocument document)
    {
        HashSet<LevelKey> levels = [];
        foreach (var line in document.Lines)
        {
            levels.Add(new(line.ItemCode, document.WarehouseCode));
            if (document.Kind == StockKind.Transfer) levels.Add(new(line.ItemCode, document.ToWarehouseCode!));
        }
        return levels;
    }

    /// <summary>The warehouse, locations, items, batches and serial numbers a new document names must exist and take what the document does.</summary>
    public async Task<Refusal?> CheckAsync(StockDocument document, CancellationToken ct)
    {
        if (document.OrderNumber is { } deliveryOrder && document.AgainstSalesOrder)
        {
            if (await salesOrders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(document.CompanyCode, deliveryOrder), ct) is not { } sales)
                return new($"There is no order {deliveryOrder} in company {document.CompanyCode}. Orders arrive when Sales approves them.");
            if ((document.CustomerReturn ? OrderDeliveries.CheckReturn(document, sales) : OrderDeliveries.Check(document, sales)) is { } because) return new(because);
        }
        else if (document.OrderNumber is { } orderNumber)
        {
            if (await orders.FirstOrDefaultAsync(new OrderCopyByNumberSpec(document.CompanyCode, orderNumber), ct) is not { } order)
                return new($"There is no order {orderNumber} in company {document.CompanyCode}. Orders arrive when Purchasing approves them.");
            if (OrderReceipts.Check(document, order, await OrderReceipts.ToleranceAsync(tolerances, document.CompanyCode, ct)) is { } why) return new(why);
        }

        var codes = new HashSet<string> { document.WarehouseCode };
        if (document.ToWarehouseCode is not null) codes.Add(document.ToWarehouseCode);
        var found = new Dictionary<string, Warehouse>();
        foreach (var code in codes)
        {
            if (await warehouses.FirstOrDefaultAsync(new WarehouseByCodeSpec(document.CompanyCode, code), ct) is not { } warehouse)
                return new($"There is no warehouse {code} in company {document.CompanyCode}.");
            found[code] = warehouse;
        }

        var source = found[document.WarehouseCode];
        var target = document.ToWarehouseCode is { } to ? found[to] : source;
        var comesIn = document.Kind is StockKind.Receipt or StockKind.Transfer;

        // New stock goes only to an active warehouse and location; stock out may leave one that was closed with stock still in it.
        if (comesIn && !target.IsActive) return new($"The warehouse {target.Code} is not active.");

        var itemCodes = document.Lines.Select(l => l.ItemCode).Distinct().ToList();
        var known = (await items.ListAsync(new ItemCopiesByCodesSpec(itemCodes), ct)).ToDictionary(i => i.Code);
        var received = new HashSet<(string Item, string Serial)>();

        foreach (var line in document.Lines)
        {
            string Line(string what) => $"Line {line.LineNumber}: {what}";

            if (!known.TryGetValue(line.ItemCode, out var item))
                return new(Line($"there is no item {line.ItemCode}. If MasterData has it, bring the items in from the stock screen."));
            if (!item.IsStockable) return new(Line($"{item.Code} is not a stocked item."));

            var adds = document.Kind == StockKind.Receipt || (document.Kind == StockKind.Adjustment && line.Quantity > 0);
            if (adds && !item.IsActive) return new(Line($"{item.Code} is not active."));

            if (await CheckTrackingAsync(document, line, item, adds, received, Line, ct) is { } tracking) return tracking;

            var location = source.Locations.FirstOrDefault(l => l.Code == line.LocationCode);
            if (location is null) return new(Line($"the warehouse {source.Code} has no location {line.LocationCode}."));
            if (adds && !location.IsActive) return new(Line($"the location {location.Code} is not active."));

            if (document.Kind == StockKind.Transfer)
            {
                var place = target.Locations.FirstOrDefault(l => l.Code == line.ToLocationCode);
                if (place is null) return new(Line($"the warehouse {target.Code} has no location {line.ToLocationCode}."));
                if (!place.IsActive) return new(Line($"the location {place.Code} is not active."));
            }
        }
        return null;
    }

    private async Task<Refusal?> CheckTrackingAsync(
        StockDocument document, StockLine line, ItemCopy item, bool adds, HashSet<(string Item, string Serial)> received, Func<string, string> Line, CancellationToken ct)
    {
        var serials = line.SerialList;
        switch (item.Tracking)
        {
            case Tracking.None:
                if (line.BatchCode is not null || line.ExpiryDate is not null || serials.Count > 0)
                    return new(Line($"{item.Code} is not tracked by batch or serial number."));
                return null;

            case Tracking.Batch:
                if (serials.Count > 0) return new(Line($"{item.Code} is tracked by batch, not by serial number."));
                if (!adds) return null; // an issue names a batch or takes the one that expires first
                if (line.BatchCode is null) return new(Line($"enter the batch of {item.Code}."));
                if (line.ExpiryDate is { } expiry && expiry < document.Date) return new(Line($"the batch {line.BatchCode} expires {expiry:yyyy-MM-dd}, before the document's date."));
                foreach (var row in await balances.ListAsync(new LotRowsSpec(document.CompanyCode, item.Code, line.BatchCode), ct))
                {
                    if (row.ExpiryDate != line.ExpiryDate)
                        return new(Line($"the batch {line.BatchCode} of {item.Code} is already in stock {(row.ExpiryDate is { } e ? $"expiring {e:yyyy-MM-dd}" : "with no expiry")}; use the same expiry date."));
                }
                return null;

            default: // Serial
                if (line.BatchCode is not null || line.ExpiryDate is not null) return new(Line($"{item.Code} is tracked by serial number, not by batch."));
                if (decimal.Truncate(line.Quantity) != line.Quantity) return new(Line("serial numbers are counted in whole units."));
                if (!adds) return null; // an issue names serial numbers or takes the oldest
                if (serials.Count == 0) return new(Line($"enter {Show(line.Quantity)} serial numbers for {item.Code}."));
                foreach (var serial in serials)
                {
                    if (!received.Add((item.Code, serial))) return new(Line($"the serial number {serial} of {item.Code} comes in twice in this document."));
                }
                var held = await balances.ListAsync(new SerialsInStockSpec(document.CompanyCode, item.Code, serials.ToList()), ct);
                if (held.Count > 0)
                    return new(Line($"the serial number {held[0].Lot} of {item.Code} is already in stock at {held[0].LocationCode} in {held[0].WarehouseCode}."));
                return null;
        }
    }

    /// <summary>
    /// Writes the moves of a draft: stock in at its cost, stock out at the average cost (a serial number at the cost it came
    /// in at), a transfer out at that and in at the same value. Returns what each line moved, or why the document cannot post.
    /// </summary>
    public async Task<(Dictionary<int, decimal>? Values, Refusal? Refusal)> ApplyAsync(
        StockDocument document, string number, DateTimeOffset at, bool allowNegative, CancellationToken ct)
    {
        var tracking = (await items.ListAsync(new ItemCopiesByCodesSpec([.. document.Lines.Select(l => l.ItemCode).Distinct()]), ct)).ToDictionary(i => i.Code, i => i.Tracking);
        var values = new Dictionary<int, decimal>();
        foreach (var line in document.Lines.OrderBy(l => l.LineNumber))
        {
            var track = tracking.GetValueOrDefault(line.ItemCode);
            var quantity = line.Quantity;
            switch (document.Kind)
            {
                case StockKind.Receipt:
                    values[line.LineNumber] = await InAsync(document, number, line, track, document.WarehouseCode, line.LocationCode, quantity, line.UnitCost!.Value, at, ct);
                    break;
                case StockKind.Adjustment when quantity > 0:
                {
                    var cost = line.UnitCost ?? store.Level(new(line.ItemCode, document.WarehouseCode)).AverageCost;
                    values[line.LineNumber] = await InAsync(document, number, line, track, document.WarehouseCode, line.LocationCode, quantity, cost, at, ct);
                    break;
                }
                case StockKind.Issue or StockKind.Adjustment:
                {
                    var (taken, refusal) = await OutAsync(document, number, line, track, document.WarehouseCode, line.LocationCode, Math.Abs(quantity), allowNegative, at, ct);
                    if (refusal is not null) return (null, refusal);
                    values[line.LineNumber] = taken!.Sum(p => p.Value);
                    break;
                }
                case StockKind.Transfer:
                {
                    var (taken, refusal) = await OutAsync(document, number, line, track, document.WarehouseCode, line.LocationCode, quantity, allowNegative, at, ct);
                    if (refusal is not null) return (null, refusal);
                    await BringInAsync(document, number, line, document.ToWarehouseCode!, line.ToLocationCode!, taken!, null, at, ct);
                    values[line.LineNumber] = taken!.Sum(p => p.Value);
                    break;
                }
            }
        }
        return (values, null);
    }

    /// <summary>
    /// Writes the opposite of each move of the original, at the value it had, in the same order. Stock that went in comes
    /// out again, so the quantity must still be there unless the company allows negative stock.
    /// </summary>
    public async Task<(Dictionary<int, decimal>? Values, Refusal? Refusal)> ApplyReversalAsync(
        StockDocument reversal, string number, IReadOnlyList<StockMove> original, DateTimeOffset at, bool allowNegative, CancellationToken ct)
    {
        var values = new Dictionary<int, decimal>();
        foreach (var move in original)
        {
            var level = store.Level(new(move.ItemCode, move.WarehouseCode));
            var balance = await store.BalanceAsync(reversal.CompanyCode, new(move.ItemCode, move.WarehouseCode, move.LocationCode, move.Lot), ct);
            var (quantity, value) = (-move.Quantity, -move.Value);
            var what = move.Lot.Length == 0 ? move.ItemCode : $"{move.ItemCode} {move.Lot}";

            if (quantity < 0 && !allowNegative && balance.Quantity + quantity < 0)
                return (null, new($"{what} has {Show(balance.Quantity)} at {move.LocationCode} in {move.WarehouseCode}; {number} cannot take {Show(-quantity)} out again."));

            level.Add(quantity, value);
            balance.Add(quantity, move.ExpiryDate, quantity > 0 && move.Lot.Length > 0 ? Rules.Cost(value / quantity) : null);
            store.Add(new StockMove(reversal.CompanyCode, reversal.Id, number, move.LineNumber, reversal.Date, reversal.Kind, move.ItemCode,
                move.WarehouseCode, move.LocationCode, quantity, value, at, move.Lot, move.ExpiryDate));
            // A line's value is what its moves are worth; a transfer's two sides count once.
            if (quantity > 0 || reversal.Kind != StockKind.Transfer) values[move.LineNumber] = values.GetValueOrDefault(move.LineNumber) + Math.Abs(value);
        }
        return (values, null);
    }

    /// <summary>Stock comes in: the batch or serial numbers the line names, at the cost of one unit.</summary>
    private async Task<decimal> InAsync(
        StockDocument document, string number, StockLine line, Tracking track, string warehouse, string location, decimal quantity, decimal cost, DateTimeOffset at, CancellationToken ct)
    {
        var total = Rules.Money(quantity * cost);
        List<Pick> picks = track switch
        {
            Tracking.Batch => [new(line.BatchCode!, line.ExpiryDate, quantity, total)],
            Tracking.Serial => Allocate([.. line.SerialList.Select(s => new Pick(s, null, 1, 0))], total),
            _ => [new("", null, quantity, total)]
        };
        await BringInAsync(document, number, line, warehouse, location, picks, cost, at, ct);
        return total;
    }

    private async Task BringInAsync(
        StockDocument document, string number, StockLine line, string warehouse, string location, IReadOnlyList<Pick> picks, decimal? cost, DateTimeOffset at, CancellationToken ct)
    {
        var level = store.Level(new(line.ItemCode, warehouse));
        foreach (var pick in picks)
        {
            var unit = cost ?? Rules.Cost(pick.Value / pick.Quantity); // a transfer brings in what left, at the same value
            var balance = await store.BalanceAsync(document.CompanyCode, new(line.ItemCode, warehouse, location, pick.Lot), ct);
            balance.Add(pick.Quantity, pick.Expiry, pick.Lot.Length > 0 ? Rules.Cost(pick.Value / pick.Quantity) : null);
            level.Add(pick.Quantity, pick.Value, unit);
            store.Add(new StockMove(document.CompanyCode, document.Id, number, line.LineNumber, document.Date, document.Kind, line.ItemCode, warehouse,
                location, pick.Quantity, pick.Value, at, pick.Lot, pick.Expiry));
        }
    }

    /// <summary>Stock goes out: the named batch or serial numbers, or the batches that expire first and the oldest serial numbers.</summary>
    private async Task<(List<Pick>? Taken, Refusal? Refusal)> OutAsync(
        StockDocument document, string number, StockLine line, Tracking track, string warehouse, string location, decimal quantity, bool allowNegative, DateTimeOffset at,
        CancellationToken ct)
    {
        string Line(string what) => $"Line {line.LineNumber}: {what}";
        var company = document.CompanyCode;
        var level = store.Level(new(line.ItemCode, warehouse));
        List<Pick> picks;

        switch (track)
        {
            case Tracking.Serial:
            {
                var held = (await store.LotsAtAsync(company, line.ItemCode, warehouse, location, ct)).Where(b => b.Quantity > 0).ToList();
                List<StockBalance> chosen = [];
                if (line.SerialList.Count > 0)
                {
                    var byNumber = held.ToDictionary(b => b.Lot);
                    foreach (var serial in line.SerialList)
                    {
                        if (!byNumber.TryGetValue(serial, out var row))
                            return (null, new(Line($"the serial number {serial} of {line.ItemCode} is not at {location} in {warehouse}.")));
                        chosen.Add(row);
                    }
                }
                else
                {
                    if (held.Count < quantity)
                        return (null, new(Line($"{line.ItemCode} has {held.Count} serial numbers at {location} in {warehouse}, not enough for {Show(quantity)}.")));
                    chosen = [.. held.Take(decimal.ToInt32(quantity))];
                }
                picks = [.. chosen.Select(b => new Pick(b.Lot, null, 1, Rules.Money(b.UnitCost ?? level.AverageCost)))];
                break;
            }

            case Tracking.Batch:
            {
                if (line.BatchCode is { } named)
                {
                    var row = await store.BalanceAsync(company, new(line.ItemCode, warehouse, location, named), ct);
                    if (row.ExpiryDate is { } expiry && expiry < document.Date && document.Kind != StockKind.Adjustment)
                        return (null, new(Line($"the batch {named} expired {expiry:yyyy-MM-dd}; take expired stock out by an adjustment.")));
                    if (!allowNegative && row.Quantity - quantity < 0)
                        return (null, new(Line($"{line.ItemCode} batch {named} has {Show(row.Quantity)} at {location} in {warehouse}, not enough for {Show(quantity)}.")));
                    picks = [new(named, row.ExpiryDate, quantity, 0)];
                }
                else
                {
                    var held = (await store.LotsAtAsync(company, line.ItemCode, warehouse, location, ct)).Where(b => b.Quantity > 0).ToList();
                    var usable = held.Where(b => b.ExpiryDate is null || b.ExpiryDate >= document.Date)
                        .OrderBy(b => b.ExpiryDate is null).ThenBy(b => b.ExpiryDate).ThenBy(b => b.Id).ToList();
                    picks = [];
                    var left = quantity;
                    foreach (var batch in usable)
                    {
                        var take = Math.Min(left, batch.Quantity);
                        picks.Add(new(batch.Lot, batch.ExpiryDate, take, 0));
                        left -= take;
                        if (left == 0) break;
                    }
                    if (left > 0)
                    {
                        var expired = held.Where(b => b.ExpiryDate < document.Date).Sum(b => b.Quantity);
                        return (null, new(Line($"{line.ItemCode} has {Show(usable.Sum(b => b.Quantity))} that has not expired at {location} in {warehouse}, not enough for {Show(quantity)}"
                            + (expired > 0 ? $" ({Show(expired)} is expired; name the batch in an adjustment to take it out)." : "; name the batch if you mean a particular one."))));
                    }
                }
                picks = Allocate(picks, level.ValueOfIssue(quantity));
                break;
            }

            default:
            {
                var balance = await store.BalanceAsync(company, new(line.ItemCode, warehouse, location), ct);
                if (!allowNegative && balance.Quantity - quantity < 0)
                    return (null, new(Line($"{line.ItemCode} has {Show(balance.Quantity)} at {location} in {warehouse}, not enough for {Show(quantity)}.")));
                picks = [new("", null, quantity, level.ValueOfIssue(quantity))];
                break;
            }
        }

        foreach (var pick in picks)
        {
            var balance = await store.BalanceAsync(company, new(line.ItemCode, warehouse, location, pick.Lot), ct);
            balance.Add(-pick.Quantity);
            level.Add(-pick.Quantity, -pick.Value);
            store.Add(new StockMove(company, document.Id, number, line.LineNumber, document.Date, document.Kind, line.ItemCode, warehouse, location,
                -pick.Quantity, -pick.Value, at, pick.Lot, pick.Expiry));
        }
        return (picks, null);
    }

    /// <summary>Splits a value over picks by quantity, so the parts add up to the whole.</summary>
    private static List<Pick> Allocate(List<Pick> picks, decimal total)
    {
        var all = picks.Sum(p => p.Quantity);
        List<Pick> result = [];
        decimal running = 0, before = 0;
        foreach (var pick in picks)
        {
            running += pick.Quantity;
            var upTo = running == all ? total : Rules.Money(total * running / all);
            result.Add(pick with { Value = upTo - before });
            before = upTo;
        }
        return result;
    }

    private static string Show(decimal quantity) => quantity.ToString("0.####", CultureInfo.InvariantCulture);
}
