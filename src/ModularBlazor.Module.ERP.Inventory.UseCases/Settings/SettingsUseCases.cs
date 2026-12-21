using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Settings;

/// <param name="Version">0 until the company's settings are first saved.</param>
public sealed record SettingsDto(string CompanyCode, bool AllowNegativeStock, int Version);

public sealed record GetSettingsQuery(string Company) : IQuery<Result<SettingsDto>>;

public sealed class GetSettingsHandler(IReadRepository<StockSettings> settings, CompanyDirectory companies) : IQueryHandler<GetSettingsQuery, Result<SettingsDto>>
{
    public async ValueTask<Result<SettingsDto>> Handle(GetSettingsQuery query, CancellationToken ct)
    {
        var company = await companies.FindAsync(query.Company, ct);
        if (!company.IsSuccess) return company.As<CompanyCopy, SettingsDto>();
        return await settings.FirstOrDefaultAsync(new StockSettingsSpec(company.Value.Code), ct) is { } saved
            ? new SettingsDto(saved.CompanyCode, saved.AllowNegativeStock, saved.Version)
            : new SettingsDto(company.Value.Code, false, 0);
    }
}

public sealed record UpdateSettingsCommand(string Company, int Version, bool AllowNegativeStock) : ICommand<Result<SettingsDto>>;

public sealed class UpdateSettingsHandler(IRepository<StockSettings> settings, CompanyDirectory companies, IIntegrationEvents events)
    : ICommandHandler<UpdateSettingsCommand, Result<SettingsDto>>
{
    public async ValueTask<Result<SettingsDto>> Handle(UpdateSettingsCommand command, CancellationToken ct)
    {
        var company = await companies.FindAsync(command.Company, ct);
        if (!company.IsSuccess) return company.As<CompanyCopy, SettingsDto>();

        var saved = await settings.FirstOrDefaultAsync(new StockSettingsSpec(company.Value.Code), ct);
        if (saved is null)
        {
            if (command.Version != 0) return Result<SettingsDto>.Conflict(Stale.Message("The stock settings"));
            saved = StockSettings.Create(company.Value.Code, command.AllowNegativeStock);
            Publish(events, saved);
            await settings.AddAsync(saved, ct);
        }
        else
        {
            if (saved.Version != command.Version) return Result<SettingsDto>.Conflict(Stale.Message("The stock settings"));
            saved.Update(command.AllowNegativeStock);
            Publish(events, saved);
            await settings.UpdateAsync(saved, ct);
        }
        return new SettingsDto(saved.CompanyCode, saved.AllowNegativeStock, saved.Version);
    }

    private static void Publish(IIntegrationEvents events, StockSettings s) => events.Publish(
        InventoryEvents.SettingsChanged, new SettingsChanged(s.CompanyCode, s.AllowNegativeStock, s.Version), $"settings:{s.CompanyCode}");
}
