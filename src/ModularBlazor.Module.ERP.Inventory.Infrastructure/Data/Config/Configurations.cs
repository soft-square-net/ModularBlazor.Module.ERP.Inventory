using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModularBlazor.Module.ERP.Inventory.Core;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Data.Config;

public sealed class CompanyCopyConfiguration : IEntityTypeConfiguration<CompanyCopy>
{
    public void Configure(EntityTypeBuilder<CompanyCopy> company)
    {
        company.ToTable("companies");
        company.Property(c => c.Code).HasMaxLength(Rules.CompanyCodeMaxLength);
        company.Property(c => c.NameEn).HasMaxLength(Rules.NameMaxLength);
        company.Property(c => c.NameAr).HasMaxLength(Rules.NameMaxLength);
        company.Property(c => c.BaseCurrency).HasMaxLength(3);
        company.HasIndex(c => new { c.TenantId, c.Code }).IsUnique();
    }
}

public sealed class ItemCopyConfiguration : IEntityTypeConfiguration<ItemCopy>
{
    public void Configure(EntityTypeBuilder<ItemCopy> item)
    {
        item.ToTable("items");
        item.Property(i => i.Code).HasMaxLength(ItemCopy.CodeMaxLength);
        item.Property(i => i.NameEn).HasMaxLength(Rules.NameMaxLength);
        item.Property(i => i.NameAr).HasMaxLength(Rules.NameMaxLength);
        item.Property(i => i.UnitCode).HasMaxLength(10);
        item.Property(i => i.Tracking).HasConversion<string>().HasMaxLength(10);
        item.Property(i => i.Barcode).HasMaxLength(50);
        item.HasIndex(i => new { i.TenantId, i.Code }).IsUnique();
    }
}

public sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> warehouse)
    {
        warehouse.ToTable("warehouses");
        warehouse.Property(w => w.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        warehouse.Property(w => w.Code).HasMaxLength(Rules.CodeMaxLength);
        warehouse.Property(w => w.NameEn).HasMaxLength(Rules.NameMaxLength);
        warehouse.Property(w => w.NameAr).HasMaxLength(Rules.NameMaxLength);
        warehouse.Property(w => w.LedgerRole).HasMaxLength(Rules.LedgerRoleMaxLength).HasDefaultValue(Rules.DefaultLedgerRole);
        warehouse.Property(w => w.Version).IsConcurrencyToken();
        warehouse.HasIndex(w => new { w.TenantId, w.CompanyCode, w.Code }).IsUnique();
        warehouse.OwnsMany(w => w.Locations, location =>
        {
            location.ToTable("warehouse_locations");
            location.WithOwner().HasForeignKey("WarehouseId");
            location.Property<int>("Id");
            location.HasKey("Id");
            location.Property(l => l.Code).HasMaxLength(Rules.CodeMaxLength);
            location.Property(l => l.NameEn).HasMaxLength(Rules.NameMaxLength);
            location.Property(l => l.NameAr).HasMaxLength(Rules.NameMaxLength);
            location.HasIndex("WarehouseId", nameof(Location.Code)).IsUnique();
        });
        warehouse.Navigation(w => w.Locations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class StockSettingsConfiguration : IEntityTypeConfiguration<StockSettings>
{
    public void Configure(EntityTypeBuilder<StockSettings> settings)
    {
        settings.ToTable("stock_settings");
        settings.Property(s => s.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        settings.Property(s => s.Version).IsConcurrencyToken();
        settings.HasIndex(s => new { s.TenantId, s.CompanyCode }).IsUnique();
    }
}

public sealed class StockDocumentConfiguration : IEntityTypeConfiguration<StockDocument>
{
    public void Configure(EntityTypeBuilder<StockDocument> document)
    {
        document.ToTable("stock_documents");
        document.Property(d => d.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        document.Property(d => d.Kind).HasConversion<string>().HasMaxLength(12);
        document.Property(d => d.Status).HasConversion<string>().HasMaxLength(10);
        document.Property(d => d.Number).HasMaxLength(StockDocument.NumberMaxLength);
        document.Property(d => d.WarehouseCode).HasMaxLength(Rules.CodeMaxLength);
        document.Property(d => d.ToWarehouseCode).HasMaxLength(Rules.CodeMaxLength);
        document.Property(d => d.Reference).HasMaxLength(StockDocument.ReferenceMaxLength);
        document.Property(d => d.OrderNumber).HasMaxLength(OrderCopy.NumberMaxLength);
        document.Property(d => d.ProductionOrder).HasMaxLength(StockDocument.NumberMaxLength);
        document.Property(d => d.Notes).HasMaxLength(StockDocument.TextMaxLength);
        document.Property(d => d.ReversesNumber).HasMaxLength(StockDocument.NumberMaxLength);
        document.Property(d => d.ReversedByNumber).HasMaxLength(StockDocument.NumberMaxLength);
        document.Property(d => d.CreatedBy).HasMaxLength(StockDocument.UserMaxLength);
        document.Property(d => d.PostedBy).HasMaxLength(StockDocument.UserMaxLength);
        document.Property(d => d.LedgerStatus).HasConversion<string>().HasMaxLength(10).HasDefaultValue(LedgerStatus.None);
        document.Property(d => d.LedgerEntry).HasMaxLength(StockDocument.NumberMaxLength);
        document.Property(d => d.LedgerCode).HasMaxLength(50);
        document.Property(d => d.LedgerReason).HasMaxLength(StockDocument.TextMaxLength);
        document.Property(d => d.Version).IsConcurrencyToken();
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.Date });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.Number });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.ReversesId });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.OrderNumber });
        document.OwnsMany(d => d.Lines, line =>
        {
            line.ToTable("stock_lines");
            line.WithOwner().HasForeignKey("StockDocumentId");
            line.HasKey(l => l.Id);
            line.Property(l => l.ItemCode).HasMaxLength(ItemCopy.CodeMaxLength);
            line.Property(l => l.LocationCode).HasMaxLength(Rules.CodeMaxLength);
            line.Property(l => l.ToLocationCode).HasMaxLength(Rules.CodeMaxLength);
            line.Property(l => l.Quantity).HasPrecision(19, 4);
            line.Property(l => l.UnitCost).HasPrecision(19, 6);
            line.Property(l => l.BatchCode).HasMaxLength(Rules.LotMaxLength);
            line.Property(l => l.Serials).HasMaxLength(Rules.SerialsMaxLength);
            line.Property(l => l.PostedValue).HasPrecision(19, 4);
        });
        document.Navigation(d => d.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class OrderCopyConfiguration : IEntityTypeConfiguration<OrderCopy>
{
    public void Configure(EntityTypeBuilder<OrderCopy> order)
    {
        order.ToTable("purchase_orders");
        order.Property(o => o.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        order.Property(o => o.Number).HasMaxLength(OrderCopy.NumberMaxLength);
        order.Property(o => o.Status).HasMaxLength(20);
        order.Property(o => o.SupplierCode).HasMaxLength(30);
        order.Property(o => o.Currency).HasMaxLength(3);
        order.HasIndex(o => new { o.TenantId, o.CompanyCode, o.Number }).IsUnique();
        order.OwnsMany(o => o.Lines, line =>
        {
            line.ToTable("purchase_order_lines");
            line.WithOwner().HasForeignKey("OrderCopyId");
            line.HasKey(l => l.Id);
            line.Property(l => l.ItemCode).HasMaxLength(ItemCopy.CodeMaxLength);
            line.Property(l => l.Quantity).HasPrecision(19, 4);
            line.Property(l => l.UnitPrice).HasPrecision(19, 6);
            line.Property(l => l.ReceivedQuantity).HasPrecision(19, 4);
        });
        order.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class SalesOrderCopyConfiguration : IEntityTypeConfiguration<SalesOrderCopy>
{
    public void Configure(EntityTypeBuilder<SalesOrderCopy> order)
    {
        order.ToTable("sales_orders");
        order.Property(o => o.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        order.Property(o => o.Number).HasMaxLength(OrderCopy.NumberMaxLength);
        order.Property(o => o.Status).HasMaxLength(20);
        order.Property(o => o.CustomerCode).HasMaxLength(30);
        order.HasIndex(o => new { o.TenantId, o.CompanyCode, o.Number }).IsUnique();
        order.OwnsMany(o => o.Lines, line =>
        {
            line.ToTable("sales_order_lines");
            line.WithOwner().HasForeignKey("SalesOrderCopyId");
            line.HasKey(l => l.Id);
            line.Property(l => l.ItemCode).HasMaxLength(ItemCopy.CodeMaxLength);
            line.Property(l => l.Quantity).HasPrecision(19, 4);
            line.Property(l => l.DeliveredQuantity).HasPrecision(19, 4);
            line.Property(l => l.InvoicedQuantity).HasPrecision(19, 4);
            line.Property(l => l.DeliveredValue).HasPrecision(19, 4);
            line.Ignore(l => l.AverageCost);
        });
        order.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class OrderToleranceConfiguration : IEntityTypeConfiguration<OrderTolerance>
{
    public void Configure(EntityTypeBuilder<OrderTolerance> tolerance)
    {
        tolerance.ToTable("purchase_tolerances");
        tolerance.Property(t => t.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        tolerance.Property(t => t.Percent).HasPrecision(5, 2);
        tolerance.HasIndex(t => new { t.TenantId, t.CompanyCode }).IsUnique();
    }
}

public sealed class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> level)
    {
        level.ToTable("stock_levels");
        level.Property(l => l.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        level.Property(l => l.ItemCode).HasMaxLength(ItemCopy.CodeMaxLength);
        level.Property(l => l.WarehouseCode).HasMaxLength(Rules.CodeMaxLength);
        level.Property(l => l.Quantity).HasPrecision(19, 4);
        level.Property(l => l.Value).HasPrecision(19, 4);
        level.Property(l => l.LastCost).HasPrecision(19, 6);
        level.Property(l => l.Version).IsConcurrencyToken();
        level.HasIndex(l => new { l.TenantId, l.CompanyCode, l.ItemCode, l.WarehouseCode }).IsUnique();
    }
}

/// <summary>
/// Oracle reads an empty string as null, so "no batch or serial number" is stored as a star (which a batch code or serial
/// number can never be) and read back as empty. Every engine stores the same.
/// </summary>
internal static class Lots
{
    public const string None = "*";
    public static readonly System.Linq.Expressions.Expression<Func<string, string>> ToColumn = lot => lot == "" ? None : lot;
    public static readonly System.Linq.Expressions.Expression<Func<string, string>> FromColumn = column => column == None ? "" : column;
}

public sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> balance)
    {
        balance.ToTable("stock_balances");
        balance.Property(b => b.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        balance.Property(b => b.ItemCode).HasMaxLength(ItemCopy.CodeMaxLength);
        balance.Property(b => b.WarehouseCode).HasMaxLength(Rules.CodeMaxLength);
        balance.Property(b => b.LocationCode).HasMaxLength(Rules.CodeMaxLength);
        balance.Property(b => b.Lot).HasMaxLength(Rules.LotMaxLength).HasConversion(Lots.ToColumn, Lots.FromColumn).HasDefaultValue("");
        balance.Property(b => b.UnitCost).HasPrecision(19, 6);
        balance.Property(b => b.Quantity).HasPrecision(19, 4);
        balance.Property(b => b.Version).IsConcurrencyToken();
        balance.HasIndex(b => new { b.TenantId, b.CompanyCode, b.ItemCode, b.WarehouseCode, b.LocationCode, b.Lot }).IsUnique();
        balance.HasIndex(b => new { b.TenantId, b.CompanyCode, b.ItemCode, b.Lot });
    }
}

public sealed class StockMoveConfiguration : IEntityTypeConfiguration<StockMove>
{
    public void Configure(EntityTypeBuilder<StockMove> move)
    {
        move.ToTable("stock_moves");
        move.Property(m => m.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        move.Property(m => m.DocumentNumber).HasMaxLength(StockDocument.NumberMaxLength);
        move.Property(m => m.Kind).HasConversion<string>().HasMaxLength(12);
        move.Property(m => m.ItemCode).HasMaxLength(ItemCopy.CodeMaxLength);
        move.Property(m => m.WarehouseCode).HasMaxLength(Rules.CodeMaxLength);
        move.Property(m => m.LocationCode).HasMaxLength(Rules.CodeMaxLength);
        move.Property(m => m.Lot).HasMaxLength(Rules.LotMaxLength).HasConversion(Lots.ToColumn, Lots.FromColumn).HasDefaultValue("");
        move.Property(m => m.Quantity).HasPrecision(19, 4);
        move.Property(m => m.Value).HasPrecision(19, 4);
        move.Property(m => m.UnitCost).HasPrecision(19, 6);
        move.HasIndex(m => new { m.TenantId, m.CompanyCode, m.ItemCode, m.WarehouseCode, m.Date });
        move.HasIndex(m => new { m.TenantId, m.CompanyCode, m.DocumentId });
    }
}

public sealed class StockCountConfiguration : IEntityTypeConfiguration<StockCount>
{
    public void Configure(EntityTypeBuilder<StockCount> count)
    {
        count.ToTable("stock_counts");
        count.Property(c => c.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        count.Property(c => c.Number).HasMaxLength(StockDocument.NumberMaxLength);
        count.Property(c => c.WarehouseCode).HasMaxLength(Rules.CodeMaxLength);
        count.Property(c => c.LocationCode).HasMaxLength(Rules.CodeMaxLength);
        count.Property(c => c.Status).HasConversion<string>().HasMaxLength(10);
        count.Property(c => c.Notes).HasMaxLength(StockCount.NotesMaxLength);
        count.Property(c => c.StartedBy).HasMaxLength(StockDocument.UserMaxLength);
        count.Property(c => c.AdjustmentNumber).HasMaxLength(StockDocument.NumberMaxLength);
        count.Property(c => c.Version).IsConcurrencyToken();
        count.Ignore(c => c.Differences);
        count.HasIndex(c => new { c.TenantId, c.CompanyCode, c.Number }).IsUnique();
        count.HasIndex(c => new { c.TenantId, c.CompanyCode, c.StartedAt });
        count.OwnsMany(c => c.Lines, line =>
        {
            line.ToTable("stock_count_lines");
            line.WithOwner().HasForeignKey("StockCountId");
            line.HasKey(l => l.Id);
            line.Property(l => l.ItemCode).HasMaxLength(ItemCopy.CodeMaxLength);
            line.Property(l => l.LocationCode).HasMaxLength(Rules.CodeMaxLength);
            line.Property(l => l.Lot).HasMaxLength(Rules.LotMaxLength).HasConversion(Lots.ToColumn, Lots.FromColumn);
            line.Property(l => l.Expected).HasPrecision(19, 4);
            line.Property(l => l.Counted).HasPrecision(19, 4);
            line.Ignore(l => l.Difference);
        });
        count.Navigation(c => c.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class ProductionRequestConfiguration : IEntityTypeConfiguration<ProductionRequest>
{
    public void Configure(EntityTypeBuilder<ProductionRequest> request)
    {
        request.ToTable("production_requests");
        request.Property(r => r.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        request.Property(r => r.RequestId).HasMaxLength(ProductionRequest.RequestIdMaxLength);
        request.Property(r => r.OrderNumber).HasMaxLength(StockDocument.NumberMaxLength);
        request.Property(r => r.Kind).HasMaxLength(10);
        request.Property(r => r.DocumentNumber).HasMaxLength(StockDocument.NumberMaxLength);
        request.Property(r => r.Reason).HasMaxLength(ProductionRequest.ReasonMaxLength);
        request.HasIndex(r => new { r.TenantId, r.CompanyCode, r.RequestId }).IsUnique();
    }
}

public sealed class StockCounterConfiguration : IEntityTypeConfiguration<StockCounter>
{
    public void Configure(EntityTypeBuilder<StockCounter> counter)
    {
        counter.ToTable("stock_counters");
        counter.Property(c => c.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        counter.Property(c => c.DocumentType).HasMaxLength(20);
        counter.HasIndex(c => new { c.TenantId, c.CompanyCode, c.DocumentType, c.Year }).IsUnique();
    }
}

