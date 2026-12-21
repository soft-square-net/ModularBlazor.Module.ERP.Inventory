namespace ModularBlazor.Module.ERP.Inventory.UseCases;

public static class InventoryPermissions
{
    public const string WarehousesRead = "erp-inventory.warehouses.read";
    public const string WarehousesWrite = "erp-inventory.warehouses.write";
    public const string SettingsRead = "erp-inventory.settings.read";
    public const string SettingsWrite = "erp-inventory.settings.write";
    public const string ItemsRead = "erp-inventory.items.read";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(WarehousesRead, "View warehouses and their locations"),
        new(WarehousesWrite, "Add and change warehouses and their locations"),
        new(SettingsRead, "View a company's stock settings"),
        new(SettingsWrite, "Change a company's stock settings") { BlockedWhileActing = true },
        new(ItemsRead, "View the items stock is kept for")
    ];
}
