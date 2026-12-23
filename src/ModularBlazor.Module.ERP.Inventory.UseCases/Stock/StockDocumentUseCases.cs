using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;
using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

public sealed record StockLineDto(
    int LineNumber, string ItemCode, string LocationCode, string? ToLocationCode, decimal Quantity, decimal? UnitCost, decimal? Value, string? Batch = null,
    DateOnly? Expiry = null, string? Serials = null, int? OrderLine = null);

public sealed record StockDocumentSummaryDto(
    int Id, StockKind Kind, StockStatus Status, string? Number, DateOnly Date, string WarehouseCode, string? ToWarehouseCode, string? Reference,
    string? ReversesNumber, string? ReversedByNumber, int LineCount, LedgerStatus LedgerStatus = LedgerStatus.None);

public sealed record StockDocumentDto(
    int Id, StockKind Kind, StockStatus Status, string? Number, DateOnly Date, string WarehouseCode, string? ToWarehouseCode, string? Reference,
    string? Notes, int? ReversesId, string? ReversesNumber, string? ReversedByNumber, string? CreatedBy, string? PostedBy, DateTimeOffset? PostedAt,
    int Version, IReadOnlyList<StockLineDto> Lines, LedgerStatus LedgerStatus = LedgerStatus.None, string? LedgerEntry = null, string? LedgerCode = null,
    string? LedgerReason = null, string? OrderNumber = null, bool CustomerReturn = false)
{
    public static StockDocumentDto From(StockDocument d) => new(
        d.Id, d.Kind, d.Status, d.Number, d.Date, d.WarehouseCode, d.ToWarehouseCode, d.Reference, d.Notes, d.ReversesId, d.ReversesNumber,
        d.ReversedByNumber, d.CreatedBy, d.PostedBy, d.PostedAt, d.Version,
        [.. d.Lines.OrderBy(l => l.LineNumber).Select(l => new StockLineDto(l.LineNumber, l.ItemCode, l.LocationCode, l.ToLocationCode, l.Quantity, l.UnitCost, l.PostedValue, l.BatchCode, l.ExpiryDate, l.Serials, l.OrderLine))],
        d.LedgerStatus, d.LedgerEntry, d.LedgerCode, d.LedgerReason, d.OrderNumber, d.CustomerReturn);

    public static StockDocumentSummaryDto Summary(StockDocument d) => new(
        d.Id, d.Kind, d.Status, d.Number, d.Date, d.WarehouseCode, d.ToWarehouseCode, d.Reference, d.ReversesNumber, d.ReversedByNumber, d.Lines.Count, d.LedgerStatus);
}

public sealed record StockDocumentPageDto(IReadOnlyList<StockDocumentSummaryDto> Items, int Total);

public sealed record ListStockDocumentsQuery(string Company, StockKind? Kind, StockStatus? Status, string? Warehouse, int Skip, int Take)
    : IQuery<Result<StockDocumentPageDto>>;

public sealed class ListStockDocumentsHandler(IReadRepository<StockDocument> documents) : IQueryHandler<ListStockDocumentsQuery, Result<StockDocumentPageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<StockDocumentPageDto>> Handle(ListStockDocumentsQuery query, CancellationToken ct)
    {
        var company = query.Company.Trim().ToUpperInvariant();
        var warehouse = string.IsNullOrWhiteSpace(query.Warehouse) ? null : query.Warehouse.Trim().ToUpperInvariant();
        var page = await documents.ListAsync(new StockDocumentPageSpec(company, query.Kind, query.Status, warehouse, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        return new StockDocumentPageDto([.. page.Select(StockDocumentDto.Summary)], await documents.CountAsync(new StockDocumentCountSpec(company, query.Kind, query.Status, warehouse), ct));
    }
}

public sealed record GetStockDocumentQuery(string Company, int Id) : IQuery<Result<StockDocumentDto>>;

public sealed class GetStockDocumentHandler(IReadRepository<StockDocument> documents) : IQueryHandler<GetStockDocumentQuery, Result<StockDocumentDto>>
{
    public async ValueTask<Result<StockDocumentDto>> Handle(GetStockDocumentQuery query, CancellationToken ct) =>
        await documents.FirstOrDefaultAsync(new StockDocumentSpec(query.Company.Trim().ToUpperInvariant(), query.Id), ct) is { } document
            ? StockDocumentDto.From(document)
            : Result<StockDocumentDto>.NotFound("There is no such document.");
}

public sealed record CreateStockDocumentCommand(
    string Company, StockKind Kind, string Warehouse, string? ToWarehouse, DateOnly Date, string? Reference, string? Notes, IReadOnlyList<StockLineInput> Lines,
    string? Order = null)
    : ICommand<Result<StockDocumentDto>>;

public sealed class CreateStockDocumentHandler(
    IRepository<StockDocument> documents, CompanyDirectory companies, StockPoster poster, IReadRepository<OrderCopy> orders, IReadRepository<SalesOrderCopy> salesOrders,
    IAccessScopes access)
    : ICommandHandler<CreateStockDocumentCommand, Result<StockDocumentDto>>
{
    public async ValueTask<Result<StockDocumentDto>> Handle(CreateStockDocumentCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, StockDocumentDto>();
        if (!found.Value.IsActive) return Result<StockDocumentDto>.Conflict($"The company {found.Value.Code} is not active.");

        var lines = command.Lines;
        var customerReturn = false;
        var orderNumber = string.IsNullOrWhiteSpace(command.Order) ? null : command.Order.Trim().ToUpperInvariant();
        if (orderNumber is not null && command.Kind == StockKind.Issue)
        {
            if (await salesOrders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(found.Value.Code, orderNumber), ct) is null)
                return Result<StockDocumentDto>.NotFound($"There is no order {orderNumber} in company {found.Value.Code}. Orders arrive when Sales approves them.");
        }
        else if (orderNumber is not null)
        {
            var order = await orders.FirstOrDefaultAsync(new OrderCopyByNumberSpec(found.Value.Code, orderNumber), ct);
            if (order is null && command.Kind == StockKind.Receipt
                && await salesOrders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(found.Value.Code, orderNumber), ct) is { } sold)
            {
                // Not a Purchasing order but a Sales one: the customer sent goods back, at the cost they went out at.
                customerReturn = true;
                lines = OrderDeliveries.WithCosts(lines, sold);
            }
            else if (order is null)
                return Result<StockDocumentDto>.NotFound($"There is no order {orderNumber} in company {found.Value.Code}. Orders arrive when Purchasing or Sales approves them.");
            else
                lines = OrderReceipts.WithPrices(lines, order);
        }

        var document = StockDocument.Create(command.Kind, found.Value.Code, command.Warehouse, command.ToWarehouse, command.Date, command.Reference, command.Notes,
            lines, access.UserId, orderNumber, customerReturn);
        if (await poster.CheckAsync(document, ct) is { } refusal) return refusal.ToResult<StockDocumentDto>();

        await documents.AddAsync(document, ct);
        return StockDocumentDto.From(document);
    }
}

public sealed record UpdateStockDocumentCommand(
    string Company, int Id, int Version, string Warehouse, string? ToWarehouse, DateOnly Date, string? Reference, string? Notes, IReadOnlyList<StockLineInput> Lines)
    : ICommand<Result<StockDocumentDto>>;

public sealed class UpdateStockDocumentHandler(IRepository<StockDocument> documents, StockPoster poster, IReadRepository<OrderCopy> orders, IReadRepository<SalesOrderCopy> salesOrders) : ICommandHandler<UpdateStockDocumentCommand, Result<StockDocumentDto>>
{
    public async ValueTask<Result<StockDocumentDto>> Handle(UpdateStockDocumentCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new StockDocumentSpec(command.Company.Trim().ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result<StockDocumentDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<StockDocumentDto>.Conflict(Stale.Message("The document"));
        if (document.Status != StockStatus.Draft) return Result<StockDocumentDto>.Conflict($"{document.Number ?? "The document"} is not a draft, so it cannot be changed.");

        var lines = command.Lines;
        if (document.Kind == StockKind.Receipt && document.OrderNumber is { } orderNumber && await orders.FirstOrDefaultAsync(new OrderCopyByNumberSpec(document.CompanyCode, orderNumber), ct) is { } order)
            lines = OrderReceipts.WithPrices(lines, order);
        else if (document.CustomerReturn && document.OrderNumber is { } returned && await salesOrders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(document.CompanyCode, returned), ct) is { } sold)
            lines = OrderDeliveries.WithCosts(lines, sold);

        document.Update(command.Warehouse, command.ToWarehouse, command.Date, command.Reference, command.Notes, lines);
        if (await poster.CheckAsync(document, ct) is { } refusal) return refusal.ToResult<StockDocumentDto>();

        await documents.UpdateAsync(document, ct);
        return StockDocumentDto.From(document);
    }
}

public sealed record DeleteStockDocumentCommand(string Company, int Id, int Version) : ICommand<Result>;

public sealed class DeleteStockDocumentHandler(IRepository<StockDocument> documents) : ICommandHandler<DeleteStockDocumentCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteStockDocumentCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new StockDocumentSpec(command.Company.Trim().ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result.Conflict(Stale.Message("The document"));
        if (document.Status != StockStatus.Draft) return Result.Conflict($"{document.Number ?? "The document"} is not a draft and stays; reverse it to undo it.");

        await documents.DeleteAsync(document, ct);
        return Result.Success();
    }
}

/// <summary>
/// Posts a draft: its number (gap-free, per company, kind and year), then its moves, and the new levels and balances, in
/// one transaction. A refusal (not enough stock) gives the number back and changes nothing.
/// </summary>
public sealed record PostStockDocumentCommand(string Company, int Id, int Version) : ICommand<Result<StockDocumentDto>>;

public sealed class PostStockDocumentHandler(
    IRepository<StockDocument> documents, IReadRepository<StockSettings> settings, IReadRepository<Warehouse> warehouses, CompanyDirectory companies,
    StockPoster poster, IStockStore store, IStockNumbers numbers, ITransactions transactions, IIntegrationEvents events, IAccessScopes access, TimeProvider clock,
    IRepository<OrderCopy> orders, IReadRepository<OrderTolerance> tolerances, IRepository<SalesOrderCopy> salesOrders)
    : ICommandHandler<PostStockDocumentCommand, Result<StockDocumentDto>>
{
    public async ValueTask<Result<StockDocumentDto>> Handle(PostStockDocumentCommand command, CancellationToken ct)
    {
        var company = command.Company.Trim().ToUpperInvariant();
        if (await documents.FirstOrDefaultAsync(new StockDocumentSpec(company, command.Id), ct) is not { } draft)
            return Result<StockDocumentDto>.NotFound("There is no such document.");
        if (draft.Version != command.Version) return Result<StockDocumentDto>.Conflict(Stale.Message("The document"));
        if (draft.Status != StockStatus.Draft) return Result<StockDocumentDto>.Conflict($"{draft.Number} is already posted.");
        if (await poster.CheckAsync(draft, ct) is { } refusal) return refusal.ToResult<StockDocumentDto>();

        // Rows and the counter are made first, outside the transaction: a race to make one is simply lost.
        var type = StockDocumentTypes.For(draft.Kind);
        var levels = StockPoster.LevelsOf(draft);
        await store.EnsureAsync(company, levels, ct);
        await numbers.EnsureAsync(company, type, draft.Date.Year, ct);
        var ledger = await LedgerFacts.LoadAsync(companies, warehouses, company, ct);
        if (!ledger.IsSuccess) return ledger.As<LedgerFacts, StockDocumentDto>();

        return await transactions.RunAsync<Result<StockDocumentDto>>(async token =>
        {
            if (await documents.FirstOrDefaultAsync(new StockDocumentSpec(company, command.Id), token) is not { } document)
                return Result<StockDocumentDto>.NotFound("There is no such document.");
            if (document.Version != command.Version) return Result<StockDocumentDto>.Conflict(Stale.Message("The document"));
            if (document.Status != StockStatus.Draft) return Result<StockDocumentDto>.Conflict($"{document.Number} is already posted.");

            // The order may have moved since the draft was checked (another receipt, a cancel): look again, inside the transaction.
            OrderCopy? order = null;
            SalesOrderCopy? delivered = null;
            if (document.OrderNumber is { } deliveryNumber && document.AgainstSalesOrder)
            {
                delivered = await salesOrders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(company, deliveryNumber), token);
                if (delivered is null) return Result<StockDocumentDto>.NotFound($"There is no order {deliveryNumber} in company {company}.");
                if ((document.CustomerReturn ? OrderDeliveries.CheckReturn(document, delivered) : OrderDeliveries.Check(document, delivered)) is { } because) return Result<StockDocumentDto>.Conflict(because);
            }
            else if (document.OrderNumber is { } orderNumber)
            {
                order = await orders.FirstOrDefaultAsync(new OrderCopyByNumberSpec(company, orderNumber), token);
                if (order is null) return Result<StockDocumentDto>.NotFound($"There is no order {orderNumber} in company {company}.");
                if (OrderReceipts.Check(document, order, await OrderReceipts.ToleranceAsync(tolerances, company, token)) is { } why) return Result<StockDocumentDto>.Conflict(why);
            }

            await store.LoadAsync(company, levels, token);
            var number = await numbers.NextAsync(company, type, document.Date, token);
            var allowNegative = (await settings.FirstOrDefaultAsync(new StockSettingsSpec(company), token))?.AllowNegativeStock ?? false;

            var at = clock.GetUtcNow();
            var (values, stopped) = await poster.ApplyAsync(document, number, at, allowNegative, token);
            if (stopped is not null) return stopped.ToResult<StockDocumentDto>();

            document.Post(number, access.UserId, at, values!);
            StockEvents.Publish(events, document, number, null, store.Added);
            if (order is not null)
            {
                OrderReceipts.Apply(order, document);
                OrderReceipts.Publish(events, document, number, null);
            }
            if (delivered is not null)
            {
                OrderDeliveries.Apply(delivered, document);
                OrderDeliveries.Publish(events, document, number, null);
            }
            LedgerRequests.Send(events, document, ledger.Value.Currency, store.Added.Select(m => (m.WarehouseCode, m.Value)), ledger.Value.Roles);
            await documents.UpdateAsync(document, token); // one SaveChanges: the document, its moves, levels and balances
            return StockDocumentDto.From(document);
        }, ct);
    }
}

/// <summary>
/// Reverses a posted document: a new posted document of the same kind with the opposite moves, at the values the original
/// moved. Refused when the stock it took in has gone (unless the company allows negative stock), and for a reversal.
/// </summary>
public sealed record ReverseStockDocumentCommand(string Company, int Id, int Version, DateOnly? Date) : ICommand<Result<StockDocumentDto>>;

public sealed class ReverseStockDocumentHandler(
    IRepository<StockDocument> documents, IReadRepository<StockMove> moves, IReadRepository<StockSettings> settings, IReadRepository<Warehouse> warehouses,
    CompanyDirectory companies, StockPoster poster, IStockStore store, IStockNumbers numbers, ITransactions transactions, IIntegrationEvents events,
    IAccessScopes access, TimeProvider clock, IRepository<OrderCopy> orders, IRepository<SalesOrderCopy> salesOrders)
    : ICommandHandler<ReverseStockDocumentCommand, Result<StockDocumentDto>>
{
    public async ValueTask<Result<StockDocumentDto>> Handle(ReverseStockDocumentCommand command, CancellationToken ct)
    {
        var company = command.Company.Trim().ToUpperInvariant();
        var type = StockDocumentTypes.Reversal;
        var preview = await documents.FirstOrDefaultAsync(new StockDocumentSpec(company, command.Id), ct);
        if (preview is null) return Result<StockDocumentDto>.NotFound("There is no such document.");
        if (preview.Version != command.Version) return Result<StockDocumentDto>.Conflict(Stale.Message("The document"));

        var date = command.Date ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        await numbers.EnsureAsync(company, type, date.Year, ct);
        var ledger = await LedgerFacts.LoadAsync(companies, warehouses, company, ct);
        if (!ledger.IsSuccess) return ledger.As<LedgerFacts, StockDocumentDto>();

        return await transactions.RunAsync<Result<StockDocumentDto>>(async token =>
        {
            if (await documents.FirstOrDefaultAsync(new StockDocumentSpec(company, command.Id), token) is not { } original)
                return Result<StockDocumentDto>.NotFound("There is no such document.");
            if (original.Version != command.Version) return Result<StockDocumentDto>.Conflict(Stale.Message("The document"));
            if (original.Status != StockStatus.Posted) return Result<StockDocumentDto>.Conflict("Only a posted document is reversed; remove a draft instead.");
            if (original.IsReversal) return Result<StockDocumentDto>.Conflict($"{original.Number} reverses {original.ReversesNumber} and stays.");
            if (original.ReversedByNumber is not null) return Result<StockDocumentDto>.Conflict($"{original.Number} was already reversed by {original.ReversedByNumber}.");
            if (date < original.Date) return Result<StockDocumentDto>.Conflict("A reversal is not dated before the document it reverses.");

            if (original.OrderNumber is { } deliveredOrder && original.AgainstSalesOrder
                && await salesOrders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(company, deliveredOrder), token) is { } deliveredCopy
                && OrderDeliveries.CheckReversal(original, deliveredCopy) is { } invoiced)
                return Result<StockDocumentDto>.Conflict(invoiced);

            var written = await moves.ListAsync(new DocumentMovesSpec(company, original.Id), token);
            HashSet<LevelKey> levels = [.. written.Select(m => new LevelKey(m.ItemCode, m.WarehouseCode))];
            await store.LoadAsync(company, levels, token);

            var number = await numbers.NextAsync(company, type, date, token);
            var allowNegative = (await settings.FirstOrDefaultAsync(new StockSettingsSpec(company), token))?.AllowNegativeStock ?? false;
            var at = clock.GetUtcNow();

            var reversal = StockDocument.CreateReversal(original, number, date, access.UserId, at);
            await documents.AddAsync(reversal, token); // its id, for its moves
            var (values, stopped) = await poster.ApplyReversalAsync(reversal, number, [.. written], at, allowNegative, token);
            if (stopped is not null) return stopped.ToResult<StockDocumentDto>();

            reversal.PostedReversal(values!);
            original.MarkReversed(number);
            StockEvents.Publish(events, reversal, number, original.Number, store.Added);
            if (original.OrderNumber is { } orderNumber && original.AgainstSalesOrder)
            {
                if (await salesOrders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(company, orderNumber), token) is { } order) OrderDeliveries.Apply(order, reversal);
                OrderDeliveries.Publish(events, reversal, number, original.Number);
            }
            else if (original.OrderNumber is { } purchaseNumber)
            {
                if (await orders.FirstOrDefaultAsync(new OrderCopyByNumberSpec(company, purchaseNumber), token) is { } order) OrderReceipts.Apply(order, reversal);
                OrderReceipts.Publish(events, reversal, number, original.Number);
            }
            LedgerRequests.Send(events, reversal, ledger.Value.Currency, store.Added.Select(m => (m.WarehouseCode, m.Value)), ledger.Value.Roles);
            await documents.UpdateAsync(original, token); // one SaveChanges for both documents, the moves, levels and balances
            return StockDocumentDto.From(reversal);
        }, ct);
    }
}

/// <summary>What a request to Finance needs besides the document: the company's currency and each warehouse's role. Read before the transaction.</summary>
internal sealed record LedgerFacts(string Currency, IReadOnlyDictionary<string, string> Roles)
{
    public static async Task<Result<LedgerFacts>> LoadAsync(CompanyDirectory companies, IReadRepository<Warehouse> warehouses, string company, CancellationToken ct)
    {
        var found = await companies.FindAsync(company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, LedgerFacts>();
        var roles = (await warehouses.ListAsync(new WarehousesSpec(found.Value.Code), ct)).ToDictionary(w => w.Code, w => w.LedgerRole);
        return new LedgerFacts(found.Value.BaseCurrency, roles);
    }
}

internal static class StockEvents
{
    /// <summary>
    /// The event carries what the moves wrote: the tracked moves of this posting, or (a replay) the moves stored for the document.
    /// </summary>
    public static void Publish(IIntegrationEvents events, StockDocument document, string number, string? reverses, IEnumerable<StockMove> written)
    {
        var moved = written.Select(m => new StockMoved(m.LineNumber, m.ItemCode, m.WarehouseCode, m.LocationCode, m.Quantity, m.Value)).ToList();
        events.Publish(InventoryEvents.StockPosted,
            new StockPosted(document.CompanyCode, document.Kind.ToString(), number, document.Date, document.WarehouseCode, document.ToWarehouseCode, reverses, moved),
            $"stock:{document.CompanyCode}:{number}");
    }
}
