using System.Text.Json;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

/// <summary>
/// Makes the stock documents Manufacturing asks for: an issue of a work order's materials (stock out at the average cost) and a
/// receipt of its finished goods (stock in at the cost Manufacturing worked out). It runs inside the inbox's transaction, which the
/// platform commits: the document, its moves, levels and balances, the request's record and the answer are written together, or
/// (a refusal) only the record and the answer. The same request id is never posted twice; a repeat is answered again.
/// </summary>
public sealed class ProductionRequestProcessor(
    IRepository<StockDocument> documents, IRepository<ProductionRequest> requests, IReadRepository<StockSettings> settings, IReadRepository<Warehouse> warehouses,
    CompanyDirectory companies, StockPoster poster, IStockStore store, IStockNumbers numbers, IIntegrationEvents events, TimeProvider clock)
{
    public const string Source = "erp-manufacturing";

    public async Task ProcessAsync(
        StockKind kind, string companyCode, string requestId, string orderNumber, string warehouse, DateOnly date, IReadOnlyList<StockLineInput> lines, CancellationToken ct)
    {
        var company = companyCode.Trim().ToUpperInvariant();
        var id = requestId.Trim();
        var order = orderNumber.Trim().ToUpperInvariant();
        var word = kind == StockKind.Issue ? "issue" : "receipt";

        var known = await requests.FirstOrDefaultAsync(new ProductionRequestSpec(company, id), ct);
        if (known is not null)
        {
            Answer(JsonSerializer.Deserialize<ProductionAnswered>(known.Answer, IntegrationEnvelope.JsonOptions)!); // the same request again: the same answer
            return;
        }

        async Task RefuseAsync(string reason)
        {
            var answer = new ProductionAnswered(company, id, order, word, false, null, reason, []);
            Answer(answer);
            await requests.AddAsync(ProductionRequest.Refused(company, id, order, word, reason, JsonSerializer.Serialize(answer, IntegrationEnvelope.JsonOptions), clock.GetUtcNow()), ct);
        }

        var ledger = await LedgerFacts.LoadAsync(companies, warehouses, company, ct);
        if (!ledger.IsSuccess)
        {
            await RefuseAsync($"There is no company {company}.");
            return;
        }

        StockDocument draft;
        try
        {
            draft = StockDocument.Create(kind, company, warehouse, null, date, order, null, lines, Source, productionOrder: order);
        }
        catch (DomainException e)
        {
            await RefuseAsync(e.Message);
            return;
        }
        if (await poster.CheckAsync(draft, ct) is { } refusal)
        {
            await RefuseAsync(refusal.Message);
            return;
        }

        var type = StockDocumentTypes.For(kind);
        var levels = StockPoster.LevelsOf(draft);
        await store.EnsureAsync(company, levels, ct); // these clear the context's tracking: nothing of this request is tracked yet
        await numbers.EnsureAsync(company, type, date.Year, ct);

        await documents.AddAsync(draft, ct); // saved inside the inbox's transaction, for its id: the moves point at it
        await store.LoadAsync(company, levels, ct);
        var number = await numbers.NextAsync(company, type, date, ct);
        var allowNegative = (await settings.FirstOrDefaultAsync(new StockSettingsSpec(company), ct))?.AllowNegativeStock ?? false;
        var at = clock.GetUtcNow();

        var (values, stopped) = await poster.ApplyAsync(draft, number, at, allowNegative, ct);
        if (stopped is not null)
        {
            var draftId = draft.Id;
            store.Discard();
            if (await documents.FirstOrDefaultAsync(new StockDocumentSpec(company, draftId), ct) is { } leftover) await documents.DeleteAsync(leftover, ct);
            await RefuseAsync(stopped.Message);
            return;
        }

        draft.Post(number, Source, at, values!);
        StockEvents.Publish(events, draft, number, null, store.Added);
        LedgerRequests.Send(events, draft, ledger.Value.Currency, store.Added.Select(m => (m.WarehouseCode, m.Value)), ledger.Value.Roles);
        var moved = store.Added.Select(m => new ProductionMoved(m.ItemCode, m.Lot, Math.Abs(m.Quantity), Math.Abs(m.Value))).ToList();
        var posted = new ProductionAnswered(company, id, order, word, true, number, null, moved);
        Answer(posted);
        // This save also writes the document, its moves, levels and balances, which are tracked.
        await requests.AddAsync(ProductionRequest.Posted(company, id, order, word, number, JsonSerializer.Serialize(posted, IntegrationEnvelope.JsonOptions), at), ct);
    }

    private void Answer(ProductionAnswered answer) =>
        events.Publish(InventoryEvents.ProductionAnswered, answer, $"production:{answer.CompanyCode}:{answer.RequestId}");
}

public sealed class ProductionIssueRequestedHandler(ProductionRequestProcessor processor) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var request = envelope.DataAs<ProductionIssueRequested>();
        Production.Check(envelope, request.CompanyCode, request.RequestId, request.OrderNumber, request.WarehouseCode, request.Lines);
        await processor.ProcessAsync(
            StockKind.Issue, request.CompanyCode, request.RequestId, request.OrderNumber, request.WarehouseCode, request.Date,
            [.. request.Lines.Select(l => new StockLineInput(l.ItemCode, Warehouse.DefaultLocationCode, null, l.Quantity, null, l.Batch, null, l.Serials))], ct);
    }
}

public sealed class ProductionReceiptRequestedHandler(ProductionRequestProcessor processor) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var request = envelope.DataAs<ProductionReceiptRequested>();
        Production.Check(envelope, request.CompanyCode, request.RequestId, request.OrderNumber, request.WarehouseCode, request.Lines);
        await processor.ProcessAsync(
            StockKind.Receipt, request.CompanyCode, request.RequestId, request.OrderNumber, request.WarehouseCode, request.Date,
            [.. request.Lines.Select(l => new StockLineInput(l.ItemCode, Warehouse.DefaultLocationCode, null, l.Quantity, l.UnitCost, l.Batch, l.Expiry, l.Serials))], ct);
    }
}

internal static class Production
{
    /// <summary>A request that cannot even be answered (no id to answer to) fails, so the event is kept as a dead letter for an administrator.</summary>
    public static void Check<T>(IntegrationEnvelope envelope, string? company, string? requestId, string? order, string? warehouse, IReadOnlyList<T>? lines)
    {
        if (envelope.Source != ProductionRequestProcessor.Source
            || string.IsNullOrWhiteSpace(company) || company.Length > Core.Rules.CompanyCodeMaxLength
            || string.IsNullOrWhiteSpace(requestId) || requestId.Length > ProductionRequest.RequestIdMaxLength
            || string.IsNullOrWhiteSpace(order) || order.Length > StockDocument.NumberMaxLength
            || string.IsNullOrWhiteSpace(warehouse) || lines is null)
            throw new InvalidOperationException($"The production request {envelope.Id} from {envelope.Source} is not well formed.");
    }
}
