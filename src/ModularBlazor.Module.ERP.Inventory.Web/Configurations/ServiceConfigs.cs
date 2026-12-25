using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Infrastructure;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;
using ModularBlazor.Module.ERP.Inventory.UseCases.Items;
using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.Web.Configurations;

public static class ServiceConfigs
{
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<InventoryOptions>(settings.GetSection("Inventory"));
        services.AddInfrastructureServices();
        services.AddScoped<CompanyDirectory>();
        services.AddScoped<StockPoster>();
        services.AddScoped<ProductionRequestProcessor>();
        services.TryAddSingleton(TimeProvider.System);

        // Integration event handlers, by pattern; the same patterns are the manifest's Subscriptions.
        services.AddIntegrationHandler<CompanyChangedHandler>(InventoryEvents.CompanyChanged);
        services.AddIntegrationHandler<EntryPostedHandler>(InventoryEvents.EntryPosted);
        services.AddIntegrationHandler<PostingRejectedHandler>(InventoryEvents.PostingRejected);
        services.AddIntegrationHandler<ItemChangedHandler>(InventoryEvents.ItemChanged);
        services.AddIntegrationHandler<OrderChangedHandler>(InventoryEvents.PurchasingOrderChanged);
        services.AddIntegrationHandler<PurchasingSettingsChangedHandler>(InventoryEvents.PurchasingSettingsChanged);
        services.AddIntegrationHandler<SalesOrderChangedHandler>(InventoryEvents.SalesOrderChanged);
        services.AddIntegrationHandler<ProductionIssueRequestedHandler>(InventoryEvents.ProductionIssueRequested);
        services.AddIntegrationHandler<ProductionReceiptRequestedHandler>(InventoryEvents.ProductionReceiptRequested);

        services.AddMediatorSourceGen();
        return services;
    }
}
