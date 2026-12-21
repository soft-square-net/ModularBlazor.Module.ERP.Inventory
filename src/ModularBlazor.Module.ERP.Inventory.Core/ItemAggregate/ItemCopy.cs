namespace ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;

/// <summary>How stock of an item is told apart. The same three values MasterData's item carries.</summary>
public enum Tracking
{
    None = 0,
    Batch = 1,
    Serial = 2
}

/// <summary>
/// What Inventory keeps of a MasterData item (items belong to the tenant, not to a company). MasterData owns it; this
/// copy follows its events. Whether it is stocked and how it is tracked never change there, so they never change here.
/// </summary>
public sealed class ItemCopy : AggregateRoot<int>, ITenantOwned
{
    public const int CodeMaxLength = 30;

    private ItemCopy() { } // EF Core

    public string TenantId { get; set; } = "";
    public string Code { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public string UnitCode { get; private set; } = "";
    public bool IsStockable { get; private set; }
    public Tracking Tracking { get; private set; }
    public string? Barcode { get; private set; }
    public bool IsActive { get; private set; }
    public int SourceVersion { get; private set; }

    public static ItemCopy Create(
        string code, string nameEn, string nameAr, string unitCode, bool isStockable, Tracking tracking, string? barcode, bool isActive, int version) =>
        new()
        {
            Code = code, NameEn = nameEn, NameAr = nameAr, UnitCode = unitCode, IsStockable = isStockable, Tracking = tracking,
            Barcode = barcode, IsActive = isActive, SourceVersion = version
        };

    /// <summary>Events can arrive out of order: an older version changes nothing.</summary>
    public void Apply(string nameEn, string nameAr, string unitCode, string? barcode, bool isActive, int version)
    {
        if (version <= SourceVersion) return;
        (NameEn, NameAr, UnitCode, Barcode, IsActive, SourceVersion) = (nameEn, nameAr, unitCode, barcode, isActive, version);
    }
}

public sealed class ItemCopyByCodeSpec : SingleResultSpecification<ItemCopy>
{
    public ItemCopyByCodeSpec(string code) => Query.Where(i => i.Code == code);
}

/// <summary>The items with these codes, untracked.</summary>
public sealed class ItemCopiesByCodesSpec : Specification<ItemCopy>
{
    public ItemCopiesByCodesSpec(IReadOnlyCollection<string> codes) => Query.Where(i => codes.Contains(i.Code)).AsNoTracking();
}

/// <summary>A page of items by code, untracked. <c>search</c> looks in codes, names and barcodes.</summary>
public sealed class ItemCopiesPageSpec : Specification<ItemCopy>
{
    public ItemCopiesPageSpec(string? search, bool stockableOnly, int page, int pageSize)
    {
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim().ToLower();
            Query.Where(i => i.Code.ToLower().Contains(text) || i.NameEn.ToLower().Contains(text) || i.NameAr.ToLower().Contains(text)
                             || (i.Barcode != null && i.Barcode.ToLower().Contains(text)));
        }
        if (stockableOnly) Query.Where(i => i.IsStockable);
        Query.OrderBy(i => i.Code).Skip((page - 1) * pageSize).Take(pageSize).AsNoTracking();
    }
}
