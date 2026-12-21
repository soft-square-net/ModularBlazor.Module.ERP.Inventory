using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Items;

public sealed record SyncItemsResult(int Added, int Updated);

/// <summary>
/// Brings in the items MasterData has, as the caller: the ones this module never heard of (made before it was installed)
/// are added, the ones it has are brought up to MasterData's version. Safe to run again.
/// </summary>
public sealed record SyncItemsCommand : ICommand<Result<SyncItemsResult>>;

public sealed class SyncItemsHandler(IRepository<ItemCopy> copies, IItemSource source) : ICommandHandler<SyncItemsCommand, Result<SyncItemsResult>>
{
    public async ValueTask<Result<SyncItemsResult>> Handle(SyncItemsCommand command, CancellationToken ct)
    {
        IReadOnlyList<ItemChanged> all;
        try { all = await source.ListAllAsync(ct); }
        catch (MasterDataUnavailableException)
        {
            return Result<SyncItemsResult>.Unavailable("MasterData cannot be reached, so the items cannot be brought in. Try again later.");
        }

        var existing = (await copies.ListAsync(ct)).ToDictionary(i => i.Code);
        var (fresh, updated) = (new List<ItemCopy>(), 0);
        foreach (var item in all)
        {
            if (existing.TryGetValue(item.Code, out var copy))
            {
                var before = copy.SourceVersion;
                copy.Apply(item.NameEn, item.NameAr, item.UnitCode, item.Barcode, item.IsActive, item.Version);
                if (copy.SourceVersion != before) updated++;
                continue;
            }
            var tracking = Enum.TryParse<Tracking>(item.Tracking, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : Tracking.None;
            fresh.Add(ItemCopy.Create(item.Code, item.NameEn, item.NameAr, item.UnitCode, item.IsStockable, tracking, item.Barcode, item.IsActive, item.Version));
        }
        if (fresh.Count > 0) await copies.AddRangeAsync(fresh, ct); // saves the updates too
        else if (updated > 0) await copies.SaveChangesAsync(ct);
        return new SyncItemsResult(fresh.Count, updated);
    }
}
