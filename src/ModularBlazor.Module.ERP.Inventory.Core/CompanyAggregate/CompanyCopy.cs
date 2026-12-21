namespace ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;

/// <summary>What Inventory keeps of a MasterData company. MasterData owns it; this copy follows its events.</summary>
public sealed class CompanyCopy : AggregateRoot<int>, ITenantOwned
{
    private CompanyCopy() { } // EF Core

    public string TenantId { get; set; } = "";
    public string Code { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public string BaseCurrency { get; private set; } = "";
    public bool IsActive { get; private set; }
    public int SourceVersion { get; private set; }

    public static CompanyCopy Create(string code, string nameEn, string nameAr, string baseCurrency, bool isActive, int version) =>
        new() { Code = code, NameEn = nameEn, NameAr = nameAr, BaseCurrency = baseCurrency, IsActive = isActive, SourceVersion = version };

    /// <summary>Events can arrive out of order: an older version changes nothing.</summary>
    public void Apply(string nameEn, string nameAr, string baseCurrency, bool isActive, int version)
    {
        if (version <= SourceVersion) return;
        (NameEn, NameAr, BaseCurrency, IsActive, SourceVersion) = (nameEn, nameAr, baseCurrency, isActive, version);
    }
}

public sealed class CompanyByCodeSpec : SingleResultSpecification<CompanyCopy>
{
    public CompanyByCodeSpec(string code) => Query.Where(c => c.Code == code);
}
