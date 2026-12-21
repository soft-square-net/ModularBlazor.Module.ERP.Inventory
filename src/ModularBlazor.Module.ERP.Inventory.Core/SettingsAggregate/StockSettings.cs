namespace ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;

/// <summary>
/// A company's stock settings. Nothing is stored until one is changed: a company without a row refuses negative stock.
/// </summary>
public sealed class StockSettings : AggregateRoot<int>, ITenantOwned
{
    private StockSettings() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";

    /// <summary>
    /// An issue may take stock below zero (a company that sells before it receives). Off by default: the issue is refused,
    /// so the books never hold stock that is not there.
    /// </summary>
    public bool AllowNegativeStock { get; private set; }

    public int Version { get; private set; }

    public static StockSettings Create(string companyCode, bool allowNegativeStock) =>
        new() { CompanyCode = Rules.Code(companyCode, Rules.CompanyCodeMaxLength), AllowNegativeStock = allowNegativeStock };

    public void Update(bool allowNegativeStock)
    {
        AllowNegativeStock = allowNegativeStock;
        Version++;
    }
}

public sealed class StockSettingsSpec : SingleResultSpecification<StockSettings>
{
    public StockSettingsSpec(string companyCode) => Query.Where(s => s.CompanyCode == companyCode);
}
