using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// Open to every signed-in user: what each one may do is decided by the API (erp-inventory.* permissions in the user's
// tenant), and the page shows its answer.
[assembly: ClientModule(Name = "Inventory", Layout = "default", RoutePrefixes = new[] { "erp-inventory" },
    Dependencies = new[] { "ModularBlazor.Module.ERP.Inventory.Client" }, Styles = new[] { "erp-inventory.css" })]

// Its group in the main menu. The title is English; i18n/ar.json translates it.
[assembly: MenuGroup("inventory", "Inventory", Icon = "warehouse", Order = 52)]
[assembly: MenuLink("erp-inventory-warehouses", "Warehouses", "erp-inventory", Parent = "inventory", Order = 1)]
[assembly: MenuLink("erp-inventory-documents", "Stock documents", "erp-inventory/documents", Parent = "inventory", Order = 2)]
[assembly: MenuLink("erp-inventory-stock", "Stock on hand", "erp-inventory/stock", Parent = "inventory", Order = 3)]
[assembly: MenuLink("erp-inventory-stock-value", "Stock value", "erp-inventory/stock-value", Parent = "inventory", Order = 6)]
[assembly: MenuLink("erp-inventory-counts", "Stock counts", "erp-inventory/counts", Parent = "inventory", Order = 5)]
[assembly: MenuLink("erp-inventory-expiry", "Batches by expiry", "erp-inventory/expiry", Parent = "inventory", Order = 4)]
