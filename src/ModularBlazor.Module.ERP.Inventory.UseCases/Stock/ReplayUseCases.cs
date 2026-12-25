using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

/// <param name="StockDocuments">How many <c>erp-inventory.stock-posted.v1</c> events were sent again (one per posted document, reversals included).</param>
/// <param name="OrderDeliveries">How many <c>erp-inventory.order-delivery.v1</c> events were sent again (deliveries, customer returns and their reversals).</param>
/// <param name="Warehouses">How many <c>erp-inventory.warehouse-changed.v1</c> events were sent again (the first page only: every warehouse of the company, so a module added later learns them).</param>
/// <param name="Next">Send it as <c>after</c> to continue: there may be more documents. Null: the company's last posted document was reached.</param>
public sealed record ReplayEventsResult(int StockDocuments, int OrderDeliveries, int? Next, int Warehouses = 0);

/// <summary>
/// Sends the events of a company's posted stock documents again, built from what is stored now by the same code that builds them
/// when a document is posted. Past events cannot be read back (the outbox is emptied a week after sending), and a module that
/// subscribed late (Reporting) has never seen them. Receivers keep a document once and take a newer version only, so sending
/// twice changes nothing; Sales records a delivery once and publishes its order again only when the delivery was new.
/// It goes by page: <paramref name="After"/> is the last document id of the previous page and <paramref name="Take"/> the page size.
/// </summary>
public sealed record ReplayEventsCommand(string Company, int After = 0, int Take = ReplayEventsHandler.DefaultTake) : ICommand<Result<ReplayEventsResult>>;

public sealed class ReplayEventsHandler(
    IRepository<StockDocument> documents, IReadRepository<StockMove> moves, IReadRepository<CompanyCopy> companies, IIntegrationEvents events,
    IReadRepository<Core.WarehouseAggregate.Warehouse> warehouses)
    : ICommandHandler<ReplayEventsCommand, Result<ReplayEventsResult>>
{
    public const int DefaultTake = 1000;
    public const int MaxTake = 5000;

    /// <summary>Documents read, published and saved together (the saves keep the change tracker and the outbox batches small).</summary>
    private const int Batch = 200;

    public async ValueTask<Result<ReplayEventsResult>> Handle(ReplayEventsCommand command, CancellationToken ct)
    {
        var company = command.Company.Trim().ToUpperInvariant();
        if (await companies.FirstOrDefaultAsync(new CompanyByCodeSpec(company), ct) is null)
            return Result<ReplayEventsResult>.NotFound($"There is no company {company}.");

        var left = Math.Clamp(command.Take, 1, MaxTake);
        var after = Math.Max(command.After, 0);
        int stock = 0, deliveries = 0, sentWarehouses = 0;
        var more = false;

        if (command.After <= 0)
        {
            foreach (var warehouse in await warehouses.ListAsync(new Core.WarehouseAggregate.WarehousesSpec(company), ct))
            {
                Warehouses.WarehouseEvents.Publish(events, warehouse);
                sentWarehouses++;
            }
            if (sentWarehouses > 0) await documents.SaveChangesAsync(ct);
        }

        while (left > 0)
        {
            var take = Math.Min(Batch, left);
            var page = await documents.ListAsync(new PostedDocumentsAfterSpec(company, after, take), ct);
            if (page.Count == 0) break;

            var written = (await moves.ListAsync(new MovesOfDocumentsSpec(company, [.. page.Select(d => d.Id)]), ct)).ToLookup(m => m.DocumentId);
            foreach (var document in page)
            {
                // The same events, built by the same code, as when the document was posted (or reversed).
                StockEvents.Publish(events, document, document.Number!, document.ReversesNumber, written[document.Id]);
                stock++;
                if (document.AgainstSalesOrder)
                {
                    OrderDeliveries.Publish(events, document, document.Number!, document.ReversesNumber);
                    deliveries++;
                }
            }
            await documents.SaveChangesAsync(ct); // the outbox rows are written by this save: nothing else changes

            after = page[^1].Id;
            left -= page.Count;
            more = page.Count == take;
            if (!more) break;
        }

        return new ReplayEventsResult(stock, deliveries, more ? after : null, sentWarehouses);
    }
}
