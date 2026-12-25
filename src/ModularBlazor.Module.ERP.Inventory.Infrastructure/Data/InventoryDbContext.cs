using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "erp_inventory" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity, stamps the
/// tenant on save and dispatches domain events. The entity mappings are the <c>IEntityTypeConfiguration</c> classes in
/// <c>Data/Config</c>; the migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>.
/// <para><see cref="UsesIntegrationEvents"/> maps the platform's integration outbox and inbox.</para>
/// </summary>
public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "erp_inventory";

    protected override bool UsesIntegrationEvents => true;

    public DbSet<CompanyCopy> Companies => Set<CompanyCopy>();
    public DbSet<ItemCopy> Items => Set<ItemCopy>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<StockSettings> StockSettings => Set<StockSettings>();
    public DbSet<StockDocument> StockDocuments => Set<StockDocument>();
    public DbSet<StockLevel> StockLevels => Set<StockLevel>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMove> StockMoves => Set<StockMove>();
    public DbSet<StockCounter> StockCounters => Set<StockCounter>();
    public DbSet<ProductionRequest> ProductionRequests => Set<ProductionRequest>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<OrderCopy> PurchaseOrders => Set<OrderCopy>();
    public DbSet<OrderTolerance> PurchaseTolerances => Set<OrderTolerance>();
    public DbSet<SalesOrderCopy> SalesOrders => Set<SalesOrderCopy>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
}
