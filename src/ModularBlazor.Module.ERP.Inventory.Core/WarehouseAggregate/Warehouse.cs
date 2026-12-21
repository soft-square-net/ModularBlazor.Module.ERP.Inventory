namespace ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;

/// <summary>A place inside a warehouse where stock is kept: a room, a rack, a bin. Its code never changes.</summary>
public sealed class Location
{
    private Location() { } // EF Core

    public string Code { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public bool IsActive { get; private set; }

    internal static Location Create(string code, string? nameEn, string? nameAr)
    {
        var location = new Location { Code = Rules.Code(code), IsActive = true };
        (location.NameEn, location.NameAr) = Rules.Names(nameEn, nameAr);
        return location;
    }

    internal void Update(string? nameEn, string? nameAr, bool isActive)
    {
        (NameEn, NameAr) = Rules.Names(nameEn, nameAr);
        IsActive = isActive;
    }
}

/// <summary>
/// Where a company keeps stock. Every warehouse has at least one active location, so a stock move always names one:
/// a new warehouse starts with <see cref="DefaultLocationCode"/>. Its code never changes. Locations are part of it, and
/// its <see cref="Version"/> covers them.
/// </summary>
public sealed class Warehouse : AggregateRoot<int>, ITenantOwned
{
    public const string DefaultLocationCode = "MAIN";

    private readonly List<Location> _locations = [];

    private Warehouse() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Code { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public bool IsActive { get; private set; }

    /// <summary>The role Finance's posting rules know this warehouse's stock by. Two warehouses with one role share an account.</summary>
    public string LedgerRole { get; private set; } = Rules.DefaultLedgerRole;

    public int Version { get; private set; }
    public IReadOnlyList<Location> Locations => _locations;

    public static Warehouse Create(string companyCode, string code, string? nameEn, string? nameAr)
    {
        var warehouse = new Warehouse { CompanyCode = Rules.Code(companyCode, Rules.CompanyCodeMaxLength), Code = Rules.Code(code), IsActive = true };
        (warehouse.NameEn, warehouse.NameAr) = Rules.Names(nameEn, nameAr);
        warehouse._locations.Add(Location.Create(DefaultLocationCode, "Main", "الرئيسي"));
        return warehouse;
    }

    /// <param name="ledgerRole">Left out (null), the role stays.</param>
    public void Update(string? nameEn, string? nameAr, bool isActive, string? ledgerRole = null)
    {
        (NameEn, NameAr) = Rules.Names(nameEn, nameAr);
        IsActive = isActive;
        if (ledgerRole is not null) LedgerRole = Rules.LedgerRole(ledgerRole);
        Version++;
    }

    public void AddLocation(string code, string? nameEn, string? nameAr)
    {
        var location = Location.Create(code, nameEn, nameAr);
        if (_locations.Any(l => l.Code == location.Code)) throw new DomainException($"The warehouse {Code} already has a location {location.Code}.");
        _locations.Add(location);
        Version++;
    }

    public void UpdateLocation(string code, string? nameEn, string? nameAr, bool isActive)
    {
        var location = _locations.FirstOrDefault(l => l.Code == Rules.Code(code)) ?? throw new DomainException($"The warehouse {Code} has no location {code}.");
        if (!isActive && location.IsActive && _locations.Count(l => l.IsActive) == 1)
            throw new DomainException("A warehouse keeps at least one active location.");
        location.Update(nameEn, nameAr, isActive);
        Version++;
    }
}

public sealed class WarehouseByCodeSpec : SingleResultSpecification<Warehouse>
{
    public WarehouseByCodeSpec(string companyCode, string code) => Query.Where(w => w.CompanyCode == companyCode && w.Code == code);
}

public sealed class WarehousesSpec : Specification<Warehouse>
{
    public WarehousesSpec(string companyCode) => Query.Where(w => w.CompanyCode == companyCode).OrderBy(w => w.Code).AsNoTracking();
}
