namespace ModularBlazor.Module.ERP.Inventory.UseCases;

public static class InventoryPermissions
{
    public const string WarehousesRead = "erp-inventory.warehouses.read";
    public const string WarehousesWrite = "erp-inventory.warehouses.write";
    public const string SettingsRead = "erp-inventory.settings.read";
    public const string SettingsWrite = "erp-inventory.settings.write";
    public const string ItemsRead = "erp-inventory.items.read";
    public const string ItemsSync = "erp-inventory.items.sync";
    public const string StockRead = "erp-inventory.stock.read";
    public const string StockWrite = "erp-inventory.stock.write";
    public const string StockPost = "erp-inventory.stock.post";
    public const string Replay = "erp-inventory.replay";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(WarehousesRead, "View warehouses and their locations"),
        new(WarehousesWrite, "Add and change warehouses and their locations"),
        new(SettingsRead, "View a company's stock settings"),
        new(SettingsWrite, "Change a company's stock settings") { BlockedWhileActing = true },
        new(ItemsRead, "View the items stock is kept for"),
        new(ItemsSync, "Bring in the items MasterData made before Inventory was installed"),
        new(StockRead, "View stock on hand, stock moves and stock documents"),
        new(StockWrite, "Write and remove draft stock documents, and start, count and close stock counts"),
        new(StockPost, "Post and reverse stock documents, and approve stock counts") { BlockedWhileActing = true },
        new(Replay, "Send the events of posted stock documents again, to bring a module that joined later up to date") { BlockedWhileActing = true }
    ];
}
