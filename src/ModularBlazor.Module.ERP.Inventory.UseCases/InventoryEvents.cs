namespace ModularBlazor.Module.ERP.Inventory.UseCases;

/// <summary>
/// The module's integration events. Each carries the whole record. Never change a published version's data: add a
/// <c>v2</c> next to it.
/// </summary>
public static class InventoryEvents
{
    public const string WarehouseChanged = "erp-inventory.warehouse-changed.v1";
    public const string SettingsChanged = "erp-inventory.settings-changed.v1";

    /// <summary>MasterData's companies and items, to keep this module's copies.</summary>
    public const string CompanyChanged = "erp-masterdata.company-changed.v1";
    public const string ItemChanged = "erp-masterdata.item-changed.v1";

    /// <summary>The patterns this module handles (the manifest's <c>Subscriptions</c>).</summary>
    public static IReadOnlyList<string> Subscriptions { get; } = [CompanyChanged, ItemChanged];
}

public sealed record WarehouseLocationChanged(string Code, string NameEn, string NameAr, bool IsActive);

public sealed record WarehouseChanged(
    string CompanyCode, string Code, string NameEn, string NameAr, bool IsActive, IReadOnlyList<WarehouseLocationChanged> Locations, int Version);

public sealed record SettingsChanged(string CompanyCode, bool AllowNegativeStock, int Version);
