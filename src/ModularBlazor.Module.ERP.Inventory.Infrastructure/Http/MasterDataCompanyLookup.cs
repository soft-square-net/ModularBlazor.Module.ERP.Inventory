using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using ModularBlazor.Module.ERP.Inventory.UseCases;

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Http;

/// <summary>
/// <see cref="ICompanyLookup"/> over MasterData's API, through the gateway, as the caller: MasterData decides who may
/// see a company. Asked only for a company this module has no copy of.
/// </summary>
public sealed class MasterDataCompanyLookup(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant,
    IOptions<InventoryOptions> options) : ICompanyLookup
{
    public async Task<CompanyInfo?> FindAsync(string code, CancellationToken ct)
    {
        if (!Uri.TryCreate(options.Value.ApiBaseUrl, UriKind.Absolute, out var gateway) || gateway.Scheme is not ("http" or "https"))
            throw new MasterDataUnavailableException("Inventory:ApiBaseUrl is not set to an http(s) address");

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{gateway.ToString().TrimEnd('/')}/api/erp-masterdata/companies/{Uri.EscapeDataString(code)}");
        var incoming = accessor.HttpContext?.Request.Headers;
        if (incoming?.Authorization.ToString() is { Length: > 0 } authorization)
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        var tenantId = incoming?[TenancyNames.Header].ToString() is { Length: > 0 } header ? header : tenant.TenantId;
        if (tenantId is not null) request.Headers.TryAddWithoutValidation(TenancyNames.Header, tenantId);

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) return null;
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<CompanyInfo>(ct);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new MasterDataUnavailableException($"MasterData could not be reached: {e.Message}", e);
        }
    }
}
