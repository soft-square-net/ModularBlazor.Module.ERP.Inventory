using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModularBlazor.Module.ERP.Inventory.Core;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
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
