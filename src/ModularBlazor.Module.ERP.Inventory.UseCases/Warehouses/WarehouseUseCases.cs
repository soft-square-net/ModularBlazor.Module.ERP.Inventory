using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Warehouses;

public sealed record LocationDto(string Code, string NameEn, string NameAr, bool IsActive)
{
    public static LocationDto From(Location l) => new(l.Code, l.NameEn, l.NameAr, l.IsActive);
}

public sealed record WarehouseDto(
    string CompanyCode, string Code, string NameEn, string NameAr, bool IsActive, int Version, IReadOnlyList<LocationDto> Locations, string LedgerRole = "stock")
{
    public static WarehouseDto From(Warehouse w) =>
        new(w.CompanyCode, w.Code, w.NameEn, w.NameAr, w.IsActive, w.Version, [.. w.Locations.OrderBy(l => l.Code).Select(LocationDto.From)], w.LedgerRole);
}

public sealed record ListWarehousesQuery(string Company) : IQuery<Result<IReadOnlyList<WarehouseDto>>>;

public sealed class ListWarehousesHandler(IReadRepository<Warehouse> warehouses, CompanyDirectory companies)
    : IQueryHandler<ListWarehousesQuery, Result<IReadOnlyList<WarehouseDto>>>
{
    public async ValueTask<Result<IReadOnlyList<WarehouseDto>>> Handle(ListWarehousesQuery query, CancellationToken ct)
    {
        var company = await companies.FindAsync(query.Company, ct);
        if (!company.IsSuccess) return company.As<CompanyCopy, IReadOnlyList<WarehouseDto>>();
        return Result<IReadOnlyList<WarehouseDto>>.Success([.. (await warehouses.ListAsync(new WarehousesSpec(company.Value.Code), ct)).Select(WarehouseDto.From)]);
    }
}

public sealed record CreateWarehouseCommand(string Company, string Code, string? NameEn, string? NameAr) : ICommand<Result<WarehouseDto>>;

public sealed class CreateWarehouseHandler(IRepository<Warehouse> warehouses, CompanyDirectory companies, IIntegrationEvents events)
    : ICommandHandler<CreateWarehouseCommand, Result<WarehouseDto>>
{
    public async ValueTask<Result<WarehouseDto>> Handle(CreateWarehouseCommand command, CancellationToken ct)
    {
        var company = await companies.FindAsync(command.Company, ct);
        if (!company.IsSuccess) return company.As<CompanyCopy, WarehouseDto>();
        if (!company.Value.IsActive) return Result<WarehouseDto>.Invalid(new ValidationError("company", $"The company {company.Value.Code} is not active."));

        var warehouse = Warehouse.Create(company.Value.Code, command.Code, command.NameEn, command.NameAr);
        if (await warehouses.FirstOrDefaultAsync(new WarehouseByCodeSpec(warehouse.CompanyCode, warehouse.Code), ct) is not null)
            return Result<WarehouseDto>.Conflict($"The company {warehouse.CompanyCode} already has a warehouse {warehouse.Code}.");

        WarehouseEvents.Publish(events, warehouse);
        await warehouses.AddAsync(warehouse, ct);
        return WarehouseDto.From(warehouse);
    }
}

public sealed record UpdateWarehouseCommand(string Company, string Code, int Version, string? NameEn, string? NameAr, bool IsActive, string? LedgerRole = null)
    : ICommand<Result<WarehouseDto>>;

public sealed class UpdateWarehouseHandler(IRepository<Warehouse> warehouses, IIntegrationEvents events) : ICommandHandler<UpdateWarehouseCommand, Result<WarehouseDto>>
{
    public ValueTask<Result<WarehouseDto>> Handle(UpdateWarehouseCommand command, CancellationToken ct) =>
        WarehouseChange.RunAsync(warehouses, events, command.Company, command.Code, command.Version,
            w => w.Update(command.NameEn, command.NameAr, command.IsActive, command.LedgerRole), ct);
}

public sealed record AddLocationCommand(string Company, string Warehouse, int Version, string Code, string? NameEn, string? NameAr) : ICommand<Result<WarehouseDto>>;

public sealed class AddLocationHandler(IRepository<Warehouse> warehouses, IIntegrationEvents events) : ICommandHandler<AddLocationCommand, Result<WarehouseDto>>
{
    public ValueTask<Result<WarehouseDto>> Handle(AddLocationCommand command, CancellationToken ct) =>
        WarehouseChange.RunAsync(warehouses, events, command.Company, command.Warehouse, command.Version,
            w => w.AddLocation(command.Code, command.NameEn, command.NameAr), ct);
}

public sealed record UpdateLocationCommand(string Company, string Warehouse, string Code, int Version, string? NameEn, string? NameAr, bool IsActive)
    : ICommand<Result<WarehouseDto>>;

public sealed class UpdateLocationHandler(IRepository<Warehouse> warehouses, IIntegrationEvents events) : ICommandHandler<UpdateLocationCommand, Result<WarehouseDto>>
{
    public ValueTask<Result<WarehouseDto>> Handle(UpdateLocationCommand command, CancellationToken ct) =>
        WarehouseChange.RunAsync(warehouses, events, command.Company, command.Warehouse, command.Version,
            w => w.UpdateLocation(command.Code, command.NameEn, command.NameAr, command.IsActive), ct);
}

/// <summary>Finds a warehouse, checks its version, changes it, publishes it and saves: the same for every change.</summary>
internal static class WarehouseChange
{
    public static async ValueTask<Result<WarehouseDto>> RunAsync(
        IRepository<Warehouse> warehouses, IIntegrationEvents events, string company, string code, int version, Action<Warehouse> change, CancellationToken ct)
    {
        var warehouse = await warehouses.FirstOrDefaultAsync(new WarehouseByCodeSpec(company.Trim().ToUpperInvariant(), code.Trim().ToUpperInvariant()), ct);
        if (warehouse is null) return Result<WarehouseDto>.NotFound($"There is no warehouse {code} in company {company}.");
        if (warehouse.Version != version) return Result<WarehouseDto>.Conflict(Stale.Message($"The warehouse {warehouse.Code}"));

        change(warehouse);
        WarehouseEvents.Publish(events, warehouse);
        await warehouses.UpdateAsync(warehouse, ct);
        return WarehouseDto.From(warehouse);
    }
}

internal static class WarehouseEvents
{
    public static void Publish(IIntegrationEvents events, Warehouse w) => events.Publish(
        InventoryEvents.WarehouseChanged,
        new WarehouseChanged(w.CompanyCode, w.Code, w.NameEn, w.NameAr, w.IsActive,
            [.. w.Locations.OrderBy(l => l.Code).Select(l => new WarehouseLocationChanged(l.Code, l.NameEn, l.NameAr, l.IsActive))], w.Version, w.LedgerRole),
        $"warehouse:{w.CompanyCode}:{w.Code}");
}
