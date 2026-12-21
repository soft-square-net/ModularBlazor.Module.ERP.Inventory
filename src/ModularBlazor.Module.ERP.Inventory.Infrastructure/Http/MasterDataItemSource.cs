using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Items;

namespace ModularBlazor.Module.ERP.Inventory.Infrastructure.Http;

/// <summary>
/// <see cref="IItemSource"/> over MasterData's item list, through the gateway, as the caller: MasterData decides who may
/// see its items. Reads page by page, up to <see cref="MaxPages"/> pages.
/// </summary>
public sealed class MasterDataItemSource(HttpClient http, IHttpContextAccessor accessor, ITenantContext tenant, IOptions<InventoryOptions> options) : IItemSource
{
    public const int PageSize = 100;
    public const int MaxPages = 200;

    private sealed record Page(List<ItemChanged> Items, int Total);

    public async Task<IReadOnlyList<ItemChanged>> ListAllAsync(CancellationToken ct)
    {
        if (!Uri.TryCreate(options.Value.ApiBaseUrl, UriKind.Absolute, out var gateway) || gateway.Scheme is not ("http" or "https"))
            throw new MasterDataUnavailableException("Inventory:ApiBaseUrl is not set to an http(s) address");

        var all = new List<ItemChanged>();
        for (var page = 1; page <= MaxPages; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"{gateway.ToString().TrimEnd('/')}/api/erp-masterdata/items?page={page}&pageSize={PageSize}");
            var incoming = accessor.HttpContext?.Request.Headers;
            if (incoming?.Authorization.ToString() is { Length: > 0 } authorization)
                request.Headers.TryAddWithoutValidation("Authorization", authorization);
            var tenantId = incoming?[TenancyNames.Header].ToString() is { Length: > 0 } header ? header : tenant.TenantId;
            if (tenantId is not null) request.Headers.TryAddWithoutValidation(TenancyNames.Header, tenantId);

            try
            {
                using var response = await http.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();
                var body = await response.Content.ReadFromJsonAsync<Page>(new JsonSerializerOptions(JsonSerializerDefaults.Web), ct)
                           ?? throw new MasterDataUnavailableException("MasterData answered with no items page.");
                all.AddRange(body.Items);
                if (all.Count >= body.Total || body.Items.Count == 0) break;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException
                                          || (e is TaskCanceledException && !ct.IsCancellationRequested))
            {
                throw new MasterDataUnavailableException($"MasterData could not be reached: {e.Message}", e);
            }
        }
        return all;
    }
}
