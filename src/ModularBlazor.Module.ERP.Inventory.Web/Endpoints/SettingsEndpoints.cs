using ModularBlazor.Module.ERP.Inventory.UseCases.Settings;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

public static class SettingsEndpoints
{
    public sealed record SettingsEdit(int Version, bool AllowNegativeStock);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", GetAsync).RequirePermission(InventoryPermissions.SettingsRead).WithName("Inventory_GetSettings");
        group.MapPut("/{company}", UpdateAsync).RequirePermission(InventoryPermissions.SettingsWrite).WithName("Inventory_UpdateSettings");
    }

    private static async Task<Results<Ok<SettingsDto>, ProblemHttpResult>> GetAsync(string company, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetSettingsQuery(company), ct)).ToOkResult();

    private static async Task<Results<Ok<SettingsDto>, ProblemHttpResult>> UpdateAsync(string company, SettingsEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateSettingsCommand(company, b.Version, b.AllowNegativeStock), ct)).ToOkResult();
}
