using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Companies;

/// <summary>
/// A company, from this module's copy. One it has not heard of (created before Inventory was installed) is asked of
/// MasterData once, as the caller, and kept.
/// </summary>
public sealed class CompanyDirectory(IRepository<CompanyCopy> copies, ICompanyLookup masterData)
{
    public async Task<Result<CompanyCopy>> FindAsync(string code, CancellationToken ct)
    {
        code = code.Trim().ToUpperInvariant();
        if (await copies.FirstOrDefaultAsync(new CompanyByCodeSpec(code), ct) is { } copy) return copy;
        try
        {
            if (await masterData.FindAsync(code, ct) is not { } company)
                return Result<CompanyCopy>.NotFound($"There is no company {code}.");
            return await copies.AddAsync(CompanyCopy.Create(company.Code, company.NameEn, company.NameAr, company.BaseCurrency,
                company.IsActive, company.Version), ct);
        }
        catch (MasterDataUnavailableException)
        {
            return Result<CompanyCopy>.Unavailable("MasterData cannot be reached, so the company cannot be checked. Try again later.");
        }
    }
}

/// <summary>This module's copy of what it reads from <c>erp-masterdata.company-changed.v1</c>.</summary>
public sealed record CompanyChanged(string Code, string NameEn, string NameAr, string BaseCurrency, bool IsActive, int Version);

/// <summary>Updates a company this module already keeps. The platform saves with the inbox row, so it never saves.</summary>
public sealed class CompanyChangedHandler(IRepository<CompanyCopy> copies) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var company = envelope.DataAs<CompanyChanged>();
        if (await copies.FirstOrDefaultAsync(new CompanyByCodeSpec(company.Code), ct) is { } copy)
            copy.Apply(company.NameEn, company.NameAr, company.BaseCurrency, company.IsActive, company.Version);
    }
}
