using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

public static class ReplayEndpoints
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/{company}", ReplayAsync).RequirePermission(InventoryPermissions.Replay).WithName("Inventory_ReplayEvents");

    /// <summary>
    /// Sends the company's posted stock documents' events again (stock posted, and order delivery for those against a Sales order), by page:
    /// send the returned <c>next</c> as <c>after</c> until it is null. Safe to repeat: receivers keep a document once.
    /// </summary>
    private static async Task<Results<Ok<ReplayEventsResult>, ProblemHttpResult>> ReplayAsync(
        string company, ISender sender, CancellationToken ct, int after = 0, int take = ReplayEventsHandler.DefaultTake) =>
        (await sender.Send(new ReplayEventsCommand(company, after, take), ct)).ToOkResult();
}
