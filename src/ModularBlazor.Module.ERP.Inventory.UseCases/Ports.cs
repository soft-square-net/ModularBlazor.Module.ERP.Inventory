namespace ModularBlazor.Module.ERP.Inventory.UseCases;

public sealed record CompanyInfo(string Code, string NameEn, string NameAr, string BaseCurrency, bool IsActive, int Version);

public interface ICompanyLookup
{
    /// <summary>Null: MasterData has no such company, or the caller may not see it.</summary>
    /// <exception cref="MasterDataUnavailableException">MasterData could not be asked.</exception>
    Task<CompanyInfo?> FindAsync(string code, CancellationToken ct);
}

public sealed class MasterDataUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The items MasterData has, read as the caller, to bring in the ones this module has not heard of.</summary>
public interface IItemSource
{
    /// <exception cref="MasterDataUnavailableException">MasterData could not be asked.</exception>
    Task<IReadOnlyList<Items.ItemChanged>> ListAllAsync(CancellationToken ct);
}

/// <summary>A database transaction around several reads and writes.</summary>
public interface ITransactions
{
    /// <summary>Commits when the result is a success; anything else, and any exception, rolls everything back.</summary>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) where T : Ardalis.Result.IResult;
}

/// <summary>Gives stock documents their numbers, per company, kind and year, without gaps.</summary>
public interface IStockNumbers
{
    /// <summary>Makes sure the counter exists. Call it before the transaction: a counter made in a race is simply found.</summary>
    Task EnsureAsync(string companyCode, string documentType, int year, CancellationToken ct);

    /// <summary>
    /// The next number, such as "RCV-2027-000001". Call it inside the transaction that saves the document: the counter
    /// stays locked until that commits, and a rollback gives the number back.
    /// </summary>
    Task<string> NextAsync(string companyCode, string documentType, DateOnly date, CancellationToken ct);
}

public readonly record struct LevelKey(string Item, string Warehouse);

public readonly record struct BalanceKey(string Item, string Warehouse, string Location);

/// <summary>The levels, balances and moves a posting changes. Rows are made before the transaction, then locked and loaded inside it.</summary>
public interface IStockStore
{
    /// <summary>Makes the rows that do not exist yet. Before the transaction.</summary>
    Task EnsureAsync(string companyCode, IEnumerable<LevelKey> levels, IEnumerable<BalanceKey> balances, CancellationToken ct);

    /// <summary>Locks the rows in a fixed order (so two postings never wait for each other in turn) and loads them. Inside the transaction.</summary>
    Task LoadAsync(string companyCode, IEnumerable<LevelKey> levels, IEnumerable<BalanceKey> balances, CancellationToken ct);

    Core.StockAggregate.StockLevel Level(LevelKey key);
    Core.StockAggregate.StockBalance Balance(BalanceKey key);
    void Add(Core.StockAggregate.StockMove move);

    /// <summary>The moves added since this store was made: what the posting being saved wrote.</summary>
    IReadOnlyList<Core.StockAggregate.StockMove> Added { get; }
}

internal static class Stale
{
    public static string Message(string what) => $"{what} was changed by someone else; reload it and try again.";
}
