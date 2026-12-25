using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

// The messages as Finance reads and writes them (its own copy of them, as BuildingBlocks 0.2.0 describes them; the
// package the module references is still 0.1.0, which has no company on a request). A shape never changes.

public sealed record DocumentRef(string SourceModule, string DocumentType, string DocumentId, int Version);

/// <param name="Amount">In the request's currency; negative takes back.</param>
public sealed record PostingLine(string Role, decimal Amount, string? CostCentre = null);

/// <summary><c>erp-inventory.posting-requested.v1</c>.</summary>
public sealed record PostingRequested(
    DocumentRef Document, string CompanyCode, DateOnly Date, string Currency, decimal ExchangeRate, IReadOnlyList<PostingLine> Lines, string? Description = null);

/// <summary><c>erp-finance.entry-posted.v1</c>.</summary>
public sealed record EntryPosted(DocumentRef Document, string CompanyCode, string EntryNumber, DateOnly Date);

/// <summary><c>erp-finance.posting-rejected.v1</c>.</summary>
public sealed record PostingRejected(DocumentRef Document, string CompanyCode, string Code, string Reason);

/// <summary>
/// What a posted stock document asks of Finance. Inventory sends facts: amounts by role, never accounts. Finance's
/// posting rules, per company, say which account each (document type, role) is and on which side.
/// <list type="bullet">
/// <item>Receipt (<c>stock-receipt</c>): <c>stock</c> in, <c>goods-received</c> against it.</item>
/// <item>Issue (<c>stock-issue</c>): <c>stock</c> out, <c>stock-issue</c> against it.</item>
/// <item>Adjustment (<c>stock-adjustment</c>): <c>stock</c> either way, <c>stock-adjustment</c> against it.</item>
/// <item>Transfer (<c>stock-transfer</c>): only the warehouses' roles, which net out unless the two warehouses differ.</item>
/// </list>
/// The stock role is the warehouse's <see cref="Warehouse.LedgerRole"/>. A reversal has the same type and the opposite
/// amounts, as a document of its own.
/// </summary>
public static class LedgerRequests
{
    public const string SourceModule = "erp-inventory";

    /// <summary>A receipt against an order is the document type <c>goods-received</c>: stock in, goods received not invoiced against it, until the bill clears it.</summary>
    public const string GoodsReceived = "goods-received";

    /// <summary>An issue against a Sales order is the document type <c>goods-delivered</c>: stock out, cost of goods sold against it.</summary>
    public const string GoodsDelivered = "goods-delivered";

    /// <summary>A receipt against a Sales order (a customer return) is the document type <c>goods-returned</c>: stock in, cost of goods sold taken back against it.</summary>
    public const string GoodsReturned = "goods-returned";

    public const string ProductionIssued = "production-issue";

    public const string ProductionReceived = "production-receipt";

    public static string TypeOf(StockDocument document) =>
        document.IsProduction ? (document.Kind == StockKind.Issue ? ProductionIssued : ProductionReceived) :
        document.OrderNumber is null ? TypeOf(document.Kind) : document.CustomerReturn ? GoodsReturned : document.Kind == StockKind.Issue ? GoodsDelivered : GoodsReceived;

    public static string TypeOf(StockKind kind) => kind switch
    {
        StockKind.Receipt => "stock-receipt",
        StockKind.Issue => "stock-issue",
        StockKind.Adjustment => "stock-adjustment",
        StockKind.Transfer => "stock-transfer",
        _ => throw new DomainException("Unknown kind of stock document.")
    };

    /// <summary>The role of the other side of the stock; a transfer has none.</summary>
    public static string? CounterRole(StockKind kind, bool againstOrder = false, bool customerReturn = false, bool production = false) => kind switch
    {
        StockKind.Receipt or StockKind.Issue when production => "work-in-progress",
        StockKind.Receipt when customerReturn => "cost-of-goods-sold",
        StockKind.Receipt => "goods-received",
        StockKind.Issue when againstOrder => "cost-of-goods-sold",
        StockKind.Issue => "stock-issue",
        StockKind.Adjustment => "stock-adjustment",
        _ => null
    };

    /// <param name="moves">What the document moved: the warehouse and the signed value, in the company's currency.</param>
    /// <param name="roleOf">A warehouse's ledger role.</param>
    /// <returns>The amounts by role, which add up to nothing; empty when there is nothing to book.</returns>
    public static IReadOnlyList<PostingLine> Lines(StockKind kind, IEnumerable<(string Warehouse, decimal Value)> moves, Func<string, string> roleOf, bool againstOrder = false, bool customerReturn = false, bool production = false)
    {
        var all = moves.ToList();
        var lines = all.GroupBy(m => roleOf(m.Warehouse)).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new PostingLine(g.Key, g.Sum(m => m.Value))).Where(l => l.Amount != 0).ToList();
        if (CounterRole(kind, againstOrder, customerReturn, production) is { } counter && all.Sum(m => m.Value) is var total and not 0)
            lines.Add(new PostingLine(counter, -total));
        return lines;
    }

    /// <summary>
    /// Sends the request for a posted document when there is something to book, and marks the document waiting for the
    /// answer. Call it inside the transaction that saves the document, so the request is saved with it.
    /// </summary>
    public static bool Send(
        IIntegrationEvents events, StockDocument document, string currency, IEnumerable<(string Warehouse, decimal Value)> moves,
        IReadOnlyDictionary<string, string> roles)
    {
        var lines = Lines(document.Kind, moves, w => roles.GetValueOrDefault(w, Core.Rules.DefaultLedgerRole), document.OrderNumber is not null, document.CustomerReturn, document.IsProduction);
        if (lines.Count == 0) return false;

        document.SendToLedger();
        var type = TypeOf(document);
        var id = document.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var what = document.IsReversal ? $"{document.Number} reverses {document.ReversesNumber}" : document.Number;
        events.Publish($"{SourceModule}.posting-requested.v1",
            new PostingRequested(new DocumentRef(SourceModule, type, id, document.LedgerAttempt), document.CompanyCode, document.Date, currency, 1m, lines, what),
            $"{type}:{id}");
        return true;
    }
}

/// <summary>Takes <c>erp-finance.entry-posted.v1</c>: the entry for a document of this module is written.</summary>
public sealed class EntryPostedHandler(IRepository<StockDocument> documents) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var answer = envelope.DataAs<EntryPosted>();
        if (await LedgerAnswers.FindAsync(documents, answer.Document, answer.CompanyCode, ct) is { } document)
            document.LedgerBooked(answer.Document.Version, answer.EntryNumber);
    }
}

/// <summary>Takes <c>erp-finance.posting-rejected.v1</c>: Finance refused. The stock stands; the document shows why.</summary>
public sealed class PostingRejectedHandler(IRepository<StockDocument> documents) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var answer = envelope.DataAs<PostingRejected>();
        if (await LedgerAnswers.FindAsync(documents, answer.Document, answer.CompanyCode, ct) is { } document)
            document.LedgerRefused(answer.Document.Version, answer.Code, answer.Reason);
    }
}

internal static class LedgerAnswers
{
    /// <summary>The document an answer is about, or null for another module's, for a document that is gone, or a malformed answer.</summary>
    public static async Task<StockDocument?> FindAsync(IRepository<StockDocument> documents, DocumentRef? reference, string? company, CancellationToken ct)
    {
        if (reference is null || reference.SourceModule != LedgerRequests.SourceModule || string.IsNullOrWhiteSpace(company)) return null;
        if (!int.TryParse(reference.DocumentId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id)) return null;
        return await documents.FirstOrDefaultAsync(new StockDocumentSpec(company.Trim().ToUpperInvariant(), id), ct);
    }
}

/// <summary>Sends a document Finance refused again, after the accountant fixed the rule or reopened the period.</summary>
public sealed record RetryLedgerCommand(string Company, int Id) : ICommand<Result<StockDocumentDto>>;

public sealed class RetryLedgerHandler(
    IRepository<StockDocument> documents, IReadRepository<StockMove> moves, IReadRepository<Warehouse> warehouses,
    Companies.CompanyDirectory companies, IIntegrationEvents events)
    : ICommandHandler<RetryLedgerCommand, Result<StockDocumentDto>>
{
    public async ValueTask<Result<StockDocumentDto>> Handle(RetryLedgerCommand command, CancellationToken ct)
    {
        var company = command.Company.Trim().ToUpperInvariant();
        if (await documents.FirstOrDefaultAsync(new StockDocumentSpec(company, command.Id), ct) is not { } document)
            return Result<StockDocumentDto>.NotFound("There is no such document.");
        if (document.LedgerStatus != LedgerStatus.Rejected)
            return Result<StockDocumentDto>.Conflict($"{document.Number} was not refused by Finance, so there is nothing to send again.");

        var found = await companies.FindAsync(company, ct);
        if (!found.IsSuccess) return found.As<Core.CompanyAggregate.CompanyCopy, StockDocumentDto>();

        var written = await moves.ListAsync(new DocumentMovesSpec(company, document.Id), ct);
        var roles = (await warehouses.ListAsync(new WarehousesSpec(company), ct)).ToDictionary(w => w.Code, w => w.LedgerRole);
        if (!LedgerRequests.Send(events, document, found.Value.BaseCurrency, written.Select(m => (m.WarehouseCode, m.Value)), roles))
            return Result<StockDocumentDto>.Conflict("There is nothing to book for this document.");

        // Sending counted a new attempt, so Finance does not take this for the refused one again.
        await documents.UpdateAsync(document, ct);
        return StockDocumentDto.From(document);
    }
}
