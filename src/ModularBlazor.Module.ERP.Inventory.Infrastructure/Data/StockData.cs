using Microsoft.EntityFrameworkCore;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases;

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data;

public sealed class Transactions(InventoryDbContext db) : ITransactions
{
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) where T : Ardalis.Result.IResult =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            db.ChangeTracker.Clear(); // a retry reads everything again
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            var result = await work(token);
            if (result.Status is Ardalis.Result.ResultStatus.Ok) await transaction.CommitAsync(token);
            return result;
        }, ct);
}

/// <summary>
/// The increment is one UPDATE, which locks the counter's row until the caller's transaction ends, on every engine.
/// A second caller waits there, so two documents never get one number.
/// </summary>
public sealed class StockNumbers(InventoryDbContext db) : IStockNumbers
{
    public async Task EnsureAsync(string companyCode, string documentType, int year, CancellationToken ct)
    {
        _ = StockDocumentTypes.Prefix(documentType); // refuses a type this module does not number
        if (await Counter(companyCode, documentType, year).AnyAsync(ct)) return;
        try
        {
            db.Add(new StockCounter(companyCode, documentType, year));
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (!await Counter(companyCode, documentType, year).AnyAsync(ct)) throw; // anything but a lost race
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<string> NextAsync(string companyCode, string documentType, DateOnly date, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A number is taken inside the transaction that saves its document.");

        var counter = Counter(companyCode, documentType, date.Year);
        if (await counter.ExecuteUpdateAsync(s => s.SetProperty(c => c.LastNumber, c => c.LastNumber + 1), ct) == 0)
            throw new InvalidOperationException($"The counter of {documentType} {date.Year} was not made before the transaction.");
        var last = await counter.Select(c => c.LastNumber).SingleAsync(ct);
        return StockCounter.Format(StockDocumentTypes.Prefix(documentType), date.Year, last);
    }

    private IQueryable<StockCounter> Counter(string companyCode, string documentType, int year) =>
        db.StockCounters.Where(c => c.CompanyCode == companyCode && c.DocumentType == documentType && c.Year == year);
}

/// <summary>
/// The levels and balances of a posting. They are made before the transaction (a race to make one is lost without harm),
/// then locked with an update that changes nothing, in key order, and loaded: so two postings of one item queue up.
/// </summary>
public sealed class StockStore(InventoryDbContext db) : IStockStore
{
    private readonly Dictionary<LevelKey, StockLevel> _levels = [];
    private readonly Dictionary<BalanceKey, StockBalance> _balances = [];
    private readonly List<StockMove> _added = [];

    public IReadOnlyList<StockMove> Added => _added;

    public async Task EnsureAsync(string companyCode, IEnumerable<LevelKey> levels, CancellationToken ct)
    {
        foreach (var key in levels.OrderBy(k => k.Warehouse, StringComparer.Ordinal).ThenBy(k => k.Item, StringComparer.Ordinal))
            await MakeAsync(db.StockLevels.Where(l => l.CompanyCode == companyCode && l.ItemCode == key.Item && l.WarehouseCode == key.Warehouse),
                () => new StockLevel(companyCode, key.Item, key.Warehouse), ct);
    }

    private async Task MakeAsync<T>(IQueryable<T> existing, Func<T> make, CancellationToken ct) where T : class
    {
        if (await existing.AnyAsync(ct)) return;
        try
        {
            db.Add(make());
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (!await existing.AnyAsync(ct)) throw; // anything but a lost race
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task LoadAsync(string companyCode, IEnumerable<LevelKey> levels, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Stock rows are locked inside the transaction that posts.");
        _levels.Clear();
        _balances.Clear();
        _added.Clear();

        foreach (var key in levels.OrderBy(k => k.Warehouse, StringComparer.Ordinal).ThenBy(k => k.Item, StringComparer.Ordinal))
        {
            var row = db.StockLevels.Where(l => l.CompanyCode == companyCode && l.ItemCode == key.Item && l.WarehouseCode == key.Warehouse);
            // An update that changes nothing locks the row, on every engine.
            await row.ExecuteUpdateAsync(s => s.SetProperty(l => l.Version, l => l.Version), ct);
            _levels[key] = await row.SingleAsync(ct);
        }
    }

    public StockLevel Level(LevelKey key) => _levels.TryGetValue(key, out var level)
        ? level
        : throw new InvalidOperationException($"The level of {key.Item} in {key.Warehouse} was not loaded.");

    public async Task<StockBalance> BalanceAsync(string companyCode, BalanceKey key, CancellationToken ct)
    {
        if (_balances.TryGetValue(key, out var known)) return known;
        RequireLocked(key.Item, key.Warehouse);

        var balance = await db.StockBalances.SingleOrDefaultAsync(
            b => b.CompanyCode == companyCode && b.ItemCode == key.Item && b.WarehouseCode == key.Warehouse && b.LocationCode == key.Location && b.Lot == key.Lot, ct);
        if (balance is null)
        {
            balance = new StockBalance(companyCode, key.Item, key.Warehouse, key.Location, key.Lot);
            db.Add(balance);
        }
        return _balances[key] = balance;
    }

    public async Task<IReadOnlyList<StockBalance>> LotsAtAsync(string companyCode, string item, string warehouse, string location, CancellationToken ct)
    {
        RequireLocked(item, warehouse);
        var held = await db.StockBalances.Where(
            b => b.CompanyCode == companyCode && b.ItemCode == item && b.WarehouseCode == warehouse && b.LocationCode == location && b.Lot != "" && b.Quantity != 0)
            .OrderBy(b => b.Id).ToListAsync(ct);
        foreach (var balance in held) _balances.TryAdd(new BalanceKey(item, warehouse, location, balance.Lot), balance); // the tracked row, not a second copy
        return [.. _balances.Values.Where(b => b.ItemCode == item && b.WarehouseCode == warehouse && b.LocationCode == location && b.Lot != "").OrderBy(b => b.Id)];
    }

    private void RequireLocked(string item, string warehouse)
    {
        if (!_levels.ContainsKey(new LevelKey(item, warehouse)))
            throw new InvalidOperationException($"The level of {item} in {warehouse} is not locked, so its balances are not read.");
    }

    public void Discard()
    {
        _levels.Clear();
        _balances.Clear();
        _added.Clear();
        db.ChangeTracker.Clear();
    }

    public void Add(StockMove move)
    {
        db.Add(move);
        _added.Add(move);
    }
}
