using System.Globalization;
using ModularBlazor.Module.ERP.Inventory.Core;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

/// <summary>Why a document cannot be saved or posted: a conflict with what the company has.</summary>
public sealed record Refusal(string Message)
{
    public Result<T> ToResult<T>() => Result<T>.Conflict(Message);
}

/// <summary>
/// What a stock document asks of the company's warehouses and items, and what posting does to them. <see cref="CheckAsync"/>
/// only reads; <see cref="Apply"/> changes levels, balances and moves, and runs inside the posting transaction.
/// </summary>
public sealed class StockPoster(IReadRepository<ItemCopy> items, IReadRepository<Warehouse> warehouses, IStockStore store)
{
    /// <summary>The rows a document touches: its item levels and the balances of its locations, in stock out and in.</summary>
    public static (HashSet<LevelKey> Levels, HashSet<BalanceKey> Balances) KeysOf(StockDocument document)
    {
        HashSet<LevelKey> levels = [];
        HashSet<BalanceKey> balances = [];
        foreach (var line in document.Lines)
        {
            levels.Add(new(line.ItemCode, document.WarehouseCode));
            balances.Add(new(line.ItemCode, document.WarehouseCode, line.LocationCode));
            if (document.Kind == StockKind.Transfer)
            {
                levels.Add(new(line.ItemCode, document.ToWarehouseCode!));
                balances.Add(new(line.ItemCode, document.ToWarehouseCode!, line.ToLocationCode!));
            }
        }
        return (levels, balances);
    }

    /// <summary>The warehouse, locations and items a new document names must exist and take what the document does.</summary>
    public async Task<Refusal?> CheckAsync(StockDocument document, CancellationToken ct)
    {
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

        foreach (var line in document.Lines)
        {
            string Line(string what) => $"Line {line.LineNumber}: {what}";

            if (!known.TryGetValue(line.ItemCode, out var item))
                return new(Line($"there is no item {line.ItemCode}. If MasterData has it, bring the items in from the stock screen."));
            if (!item.IsStockable) return new(Line($"{item.Code} is not a stocked item."));
            if (item.Tracking != Tracking.None)
                return new(Line($"{item.Code} is tracked by {item.Tracking.ToString().ToLowerInvariant()} number; tracked items can be moved once batch and serial entry arrives."));

            var adds = document.Kind == StockKind.Receipt || (document.Kind == StockKind.Adjustment && line.Quantity > 0);
            if (adds && !item.IsActive) return new(Line($"{item.Code} is not active."));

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

    /// <summary>
    /// Writes the moves of a draft: stock in at its cost, stock out at the average cost, a transfer out at the average and
    /// in at the same value. Returns what each line moved, or why the document cannot post.
    /// </summary>
    public (Dictionary<int, decimal>? Values, Refusal? Refusal) Apply(StockDocument document, string number, DateTimeOffset at, bool allowNegative)
    {
        var values = new Dictionary<int, decimal>();
        foreach (var line in document.Lines.OrderBy(l => l.LineNumber))
        {
            var quantity = line.Quantity;
            Refusal? refusal = null;
            switch (document.Kind)
            {
                case StockKind.Receipt:
                    values[line.LineNumber] = In(document, number, line, document.WarehouseCode, line.LocationCode, quantity, line.UnitCost!.Value, at);
                    break;
                case StockKind.Adjustment when quantity > 0:
                {
                    var cost = line.UnitCost ?? store.Level(new(line.ItemCode, document.WarehouseCode)).AverageCost;
                    values[line.LineNumber] = In(document, number, line, document.WarehouseCode, line.LocationCode, quantity, cost, at);
                    break;
                }
                case StockKind.Issue or StockKind.Adjustment:
                {
                    var taken = Out(document, number, line, document.WarehouseCode, line.LocationCode, Math.Abs(quantity), allowNegative, at, out refusal);
                    if (refusal is null) values[line.LineNumber] = taken;
                    break;
                }
                case StockKind.Transfer:
                {
                    var taken = Out(document, number, line, document.WarehouseCode, line.LocationCode, quantity, allowNegative, at, out refusal);
                    if (refusal is not null) break;
                    MoveIn(document, number, line, document.ToWarehouseCode!, line.ToLocationCode!, quantity, taken, null, at);
                    values[line.LineNumber] = taken;
                    break;
                }
            }
            if (refusal is not null) return (null, refusal);
        }
        return (values, null);
    }

    /// <summary>
    /// Writes the opposite of each move of the original, at the value it had, in the same order. Stock that went in comes
    /// out again, so the quantity must still be there unless the company allows negative stock.
    /// </summary>
    public (Dictionary<int, decimal>? Values, Refusal? Refusal) ApplyReversal(
        StockDocument reversal, string number, IReadOnlyList<StockMove> original, DateTimeOffset at, bool allowNegative)
    {
        var values = new Dictionary<int, decimal>();
        foreach (var move in original)
        {
            var level = store.Level(new(move.ItemCode, move.WarehouseCode));
            var balance = store.Balance(new(move.ItemCode, move.WarehouseCode, move.LocationCode));
            var (quantity, value) = (-move.Quantity, -move.Value);

            if (quantity < 0 && !allowNegative && balance.Quantity + quantity < 0)
                return (null, new($"{move.ItemCode} has {Show(balance.Quantity)} at {move.LocationCode} in {move.WarehouseCode}; {number} cannot take {Show(-quantity)} out again."));

            level.Add(quantity, value);
            balance.Add(quantity);
            store.Add(new StockMove(reversal.CompanyCode, reversal.Id, number, move.LineNumber, reversal.Date, reversal.Kind, move.ItemCode,
                move.WarehouseCode, move.LocationCode, quantity, value, at));
            values.TryAdd(move.LineNumber, Math.Abs(value)); // a transfer's two moves are worth the same
        }
        return (values, null);
    }

    private decimal In(StockDocument document, string number, StockLine line, string warehouse, string location, decimal quantity, decimal cost, DateTimeOffset at)
    {
        var value = Rules.Money(quantity * cost);
        MoveIn(document, number, line, warehouse, location, quantity, value, cost, at);
        return value;
    }

    private void MoveIn(StockDocument document, string number, StockLine line, string warehouse, string location, decimal quantity, decimal value, decimal? cost, DateTimeOffset at)
    {
        // A transfer brings in what left, at the same value; its last cost is what the stock cost per unit.
        var level = store.Level(new(line.ItemCode, warehouse));
        level.Add(quantity, value, cost ?? Rules.Cost(value / quantity));
        store.Balance(new(line.ItemCode, warehouse, location)).Add(quantity);
        store.Add(new StockMove(document.CompanyCode, document.Id, number, line.LineNumber, document.Date, document.Kind, line.ItemCode, warehouse,
            location, quantity, value, at));
    }

    private decimal Out(
        StockDocument document, string number, StockLine line, string warehouse, string location, decimal quantity, bool allowNegative, DateTimeOffset at, out Refusal? refusal)
    {
        var level = store.Level(new(line.ItemCode, warehouse));
        var balance = store.Balance(new(line.ItemCode, warehouse, location));
        refusal = null;
        if (!allowNegative && balance.Quantity - quantity < 0)
        {
            refusal = new($"Line {line.LineNumber}: {line.ItemCode} has {Show(balance.Quantity)} at {location} in {warehouse}, not enough for {Show(quantity)}.");
            return 0;
        }

        var value = level.ValueOfIssue(quantity);
        level.Add(-quantity, -value);
        balance.Add(-quantity);
        store.Add(new StockMove(document.CompanyCode, document.Id, number, line.LineNumber, document.Date, document.Kind, line.ItemCode, warehouse,
            location, -quantity, -value, at));
        return value;
    }

    private static string Show(decimal quantity) => quantity.ToString("0.####", CultureInfo.InvariantCulture);
}
