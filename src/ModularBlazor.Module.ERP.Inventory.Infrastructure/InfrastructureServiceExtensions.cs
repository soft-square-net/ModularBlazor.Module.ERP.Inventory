using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Infrastructure.Data;
using ModularBlazor.Module.ERP.Inventory.Infrastructure.Http;
using ModularBlazor.Module.ERP.Inventory.UseCases;

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure;

public static class InfrastructureServiceExtensions
{
    /// <summary>
    /// The module's data access, in the module's own container: the tenant DbContext, and through it
    /// <c>IRepository&lt;T&gt;</c> / <c>IReadRepository&lt;T&gt;</c> for every aggregate root, and the integration events
    /// (outbox to publish, inbox the host delivers subscribed events to). The connection comes from the tenant.
    /// </summary>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        services.AddTenantDbContext<InventoryDbContext>();
        services.AddIntegrationEvents<InventoryDbContext>(o => o.Source = "erp-inventory");
        services.AddScoped<ITransactions, Transactions>();
        services.AddScoped<IStockNumbers, StockNumbers>();
        services.AddScoped<IStockStore, StockStore>();
        services.AddScoped<ModularBlazor.Module.ERP.Inventory.UseCases.Reports.IStockValueData, StockValueData>();
        services.AddHttpContextAccessor();
        services.AddHttpClient<ICompanyLookup, MasterDataCompanyLookup>();
        services.AddHttpClient<IItemSource, MasterDataItemSource>();
        return services;
    }
}
