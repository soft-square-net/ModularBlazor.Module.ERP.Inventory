using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using ModularBlazor.Module.ERP.Inventory.Web.Configurations;

namespace ModularBlazor.Module.ERP.Inventory.Web;

public sealed class InventoryModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("erp-inventory", "Inventory", "0.3.0", "erp-inventory")
    {
        Description = "ERP inventory: each company's warehouses and their locations, stock settings, and the items stock is kept for.",
        DefaultSettings = new Dictionary<string, string?> { ["Inventory:ApiBaseUrl"] = "" },
        Permissions = InventoryPermissions.All,
        Subscriptions = InventoryEvents.Subscriptions
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
