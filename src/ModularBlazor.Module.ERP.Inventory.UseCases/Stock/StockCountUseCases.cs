using Mediator;
using ModularBlazor.Module.ERP.Inventory.Core;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

/// <param name="Expected">Hidden (null) while people are counting: they count what they find, not what the system says.</param>
public sealed record StockCountLineDto(
    int LineNumber, string ItemCode, string LocationCode, string? Lot, DateOnly? Expiry, decimal? Expected, decimal? Counted, decimal? Difference, bool Added);

public sealed record StockCountSummaryDto(
    int Id, string Number, CountStatus Status, string WarehouseCode, string? LocationCode, DateTimeOffset StartedAt, int LineCount, int CountedLines, string? AdjustmentNumber);

public sealed record StockCountDto(
    int Id, string Number, CountStatus Status, string WarehouseCode, string? LocationCode, string? Notes, string? StartedBy, DateTimeOffset StartedAt,
    int? AdjustmentId, string? AdjustmentNumber, int Version, IReadOnlyList<StockCountLineDto> Lines)
{
    public static StockCountDto From(StockCount c)
    {
        var showExpected = c.Status != CountStatus.Counting;
        return new(c.Id, c.Number, c.Status, c.WarehouseCode, c.LocationCode, c.Notes, c.StartedBy, c.StartedAt, c.AdjustmentId, c.AdjustmentNumber, c.Version,
            [.. c.Lines.OrderBy(l => l.LineNumber).Select(l => new StockCountLineDto(
                l.LineNumber, l.ItemCode, l.LocationCode, l.Lot.Length == 0 ? null : l.Lot, l.ExpiryDate, showExpected ? l.Expected : null, l.Counted,
                showExpected && l.Counted is not null ? l.Difference : null, !l.FromSnapshot))]);
    }

    public static StockCountSummaryDto Summary(StockCount c) => new(
        c.Id, c.Number, c.Status, c.WarehouseCode, c.LocationCode, c.StartedAt, c.Lines.Count, c.Lines.Count(l => l.Counted is not null), c.AdjustmentNumber);
}

public sealed record StockCountPageDto(IReadOnlyList<StockCountSummaryDto> Items, int Total);

public sealed record ListStockCountsQuery(string Company, CountStatus? Status, int Skip, int Take) : IQuery<Result<StockCountPageDto>>;

public sealed class ListStockCountsHandler(IReadRepository<StockCount> counts) : IQueryHandler<ListStockCountsQuery, Result<StockCountPageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<StockCountPageDto>> Handle(ListStockCountsQuery query, CancellationToken ct)
    {
        var company = query.Company.Trim().ToUpperInvariant();
        var page = await counts.ListAsync(new StockCountPageSpec(company, query.Status, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        return new StockCountPageDto([.. page.Select(StockCountDto.Summary)], await counts.CountAsync(new StockCountCountSpec(company, query.Status), ct));
    }
}

public sealed record GetStockCountQuery(string Company, int Id) : IQuery<Result<StockCountDto>>;

public sealed class GetStockCountHandler(IReadRepository<StockCount> counts) : IQueryHandler<GetStockCountQuery, Result<StockCountDto>>
{
    public async ValueTask<Result<StockCountDto>> Handle(GetStockCountQuery query, CancellationToken ct) =>
        await counts.FirstOrDefaultAsync(new StockCountSpec(query.Company.Trim().ToUpperInvariant(), query.Id), ct) is { } count
            ? StockCountDto.From(count)
            : Result<StockCountDto>.NotFound("There is no such count.");
}

/// <summary>Starts a count of a warehouse (or one location): copies what the system holds there and numbers the sheet.</summary>
public sealed record StartStockCountCommand(string Company, string Warehouse, string? Location, string? Notes) : ICommand<Result<StockCountDto>>;

public sealed class StartStockCountHandler(
    IRepository<StockCount> counts, IReadRepository<StockBalance> balances, IReadRepository<Warehouse> warehouses, CompanyDirectory companies,
    IStockNumbers numbers, ITransactions transactions, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<StartStockCountCommand, Result<StockCountDto>>
{
    public async ValueTask<Result<StockCountDto>> Handle(StartStockCountCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, StockCountDto>();
        var company = found.Value.Code;
        if (!found.Value.IsActive) return Result<StockCountDto>.Conflict($"The company {company} is not active.");

        var warehouseCode = Rules.Code(command.Warehouse);
        if (await warehouses.FirstOrDefaultAsync(new WarehouseByCodeSpec(company, warehouseCode), ct) is not { } warehouse)
            return Result<StockCountDto>.NotFound($"There is no warehouse {warehouseCode} in company {company}.");
        string? location = string.IsNullOrWhiteSpace(command.Location) ? null : Rules.Code(command.Location);
        if (location is not null && warehouse.Locations.All(l => l.Code != location))
            return Result<StockCountDto>.NotFound($"The warehouse {warehouse.Code} has no location {location}.");

        var now = clock.GetUtcNow();
        await numbers.EnsureAsync(company, StockDocumentTypes.Count, now.Year, ct);
        return await transactions.RunAsync<Result<StockCountDto>>(async token =>
        {
            var held = await balances.ListAsync(new HeldBalancesSpec(company, warehouse.Code, location), token);
            var number = await numbers.NextAsync(company, StockDocumentTypes.Count, DateOnly.FromDateTime(now.UtcDateTime), token);
            var count = StockCount.Start(company, number, warehouse.Code, location, command.Notes, access.UserId, now,
                [.. held.Select(b => new StockCount.Held(b.ItemCode, b.LocationCode, b.Lot, b.ExpiryDate, b.Quantity))]);
            await counts.AddAsync(count, token);
            return StockCountDto.From(count);
        }, ct);
    }
}

/// <summary>What the counters typed. The whole list is sent: see <see cref="StockCount.SaveCounts"/>.</summary>
public sealed record SaveStockCountCommand(string Company, int Id, int Version, IReadOnlyList<CountInput> Rows) : ICommand<Result<StockCountDto>>;

public sealed class SaveStockCountHandler(IRepository<StockCount> counts, IReadRepository<ItemCopy> items, IReadRepository<Warehouse> warehouses)
    : ICommandHandler<SaveStockCountCommand, Result<StockCountDto>>
{
    public async ValueTask<Result<StockCountDto>> Handle(SaveStockCountCommand command, CancellationToken ct)
    {
        var company = command.Company.Trim().ToUpperInvariant();
        if (await counts.FirstOrDefaultAsync(new StockCountSpec(company, command.Id), ct) is not { } count)
            return Result<StockCountDto>.NotFound("There is no such count.");
        if (count.Version != command.Version) return Result<StockCountDto>.Conflict(Stale.Message("The count"));
        if (count.Status != CountStatus.Counting) return Result<StockCountDto>.Conflict($"{count.Number} is {count.Status.ToString().ToLowerInvariant()}, so it cannot be counted.");

        count.SaveCounts(command.Rows);
        if (await CheckAsync(count, ct) is { } refusal) return refusal.ToResult<StockCountDto>();

        await counts.UpdateAsync(count, ct);
        return StockCountDto.From(count);
    }

    /// <summary>Every line names an item that is stocked, a place of the sheet, and a batch or serial number when the item is tracked.</summary>
    private async Task<Refusal?> CheckAsync(StockCount count, CancellationToken ct)
    {
        var known = (await items.ListAsync(new ItemCopiesByCodesSpec([.. count.Lines.Select(l => l.ItemCode).Distinct()]), ct)).ToDictionary(i => i.Code);
        var warehouse = await warehouses.FirstOrDefaultAsync(new WarehouseByCodeSpec(count.CompanyCode, count.WarehouseCode), ct);
        foreach (var line in count.Lines)
        {
            string Line(string what) => $"{line.ItemCode} at {line.LocationCode}: {what}";
            if (!known.TryGetValue(line.ItemCode, out var item)) return new(Line("there is no such item."));
            if (!item.IsStockable) return new(Line("it is not a stocked item."));
            if (warehouse is not null && warehouse.Locations.All(l => l.Code != line.LocationCode)) return new(Line($"the warehouse {count.WarehouseCode} has no such location."));
            if (count.LocationCode is not null && line.LocationCode != count.LocationCode) return new(Line($"this count is of the location {count.LocationCode}."));

            switch (item.Tracking)
            {
                case Tracking.None when line.Lot.Length > 0:
                    return new(Line("it is not tracked by batch or serial number."));
                case Tracking.Batch when line.Lot.Length == 0:
                    return new(Line("give the batch."));
                case Tracking.Serial when line.Lot.Length == 0:
                    return new(Line("give the serial number."));
                case Tracking.Serial when line.Counted is not null and not (0 or 1):
                    return new(Line($"a serial number is counted 1 (found) or 0 ({line.Lot})."));
                case Tracking.Serial when !line.FromSnapshot && line.Counted != 1:
                    return new(Line($"the serial number {line.Lot} is not in the system; count it as 1, or take the line out."));
            }
        }
        return null;
    }
}

public sealed record CloseStockCountCommand(string Company, int Id, int Version) : ICommand<Result<StockCountDto>>;
public sealed record ReopenStockCountCommand(string Company, int Id, int Version) : ICommand<Result<StockCountDto>>;
public sealed record CancelStockCountCommand(string Company, int Id, int Version) : ICommand<Result<StockCountDto>>;

public sealed class CloseStockCountHandler(IRepository<StockCount> counts) : ICommandHandler<CloseStockCountCommand, Result<StockCountDto>>
{
    public ValueTask<Result<StockCountDto>> Handle(CloseStockCountCommand command, CancellationToken ct) =>
        CountChange.RunAsync(counts, command.Company, command.Id, command.Version, c => c.Close(), ct);
}

public sealed class ReopenStockCountHandler(IRepository<StockCount> counts) : ICommandHandler<ReopenStockCountCommand, Result<StockCountDto>>
{
    public ValueTask<Result<StockCountDto>> Handle(ReopenStockCountCommand command, CancellationToken ct) =>
        CountChange.RunAsync(counts, command.Company, command.Id, command.Version, c => c.Reopen(), ct);
}

public sealed class CancelStockCountHandler(IRepository<StockCount> counts) : ICommandHandler<CancelStockCountCommand, Result<StockCountDto>>
{
    public ValueTask<Result<StockCountDto>> Handle(CancelStockCountCommand command, CancellationToken ct) =>
        CountChange.RunAsync(counts, command.Company, command.Id, command.Version, c => c.Cancel(), ct);
}

internal static class CountChange
{
    public static async ValueTask<Result<StockCountDto>> RunAsync(IRepository<StockCount> counts, string company, int id, int version, Action<StockCount> change, CancellationToken ct)
    {
        if (await counts.FirstOrDefaultAsync(new StockCountSpec(company.Trim().ToUpperInvariant(), id), ct) is not { } count)
            return Result<StockCountDto>.NotFound("There is no such count.");
        if (count.Version != version) return Result<StockCountDto>.Conflict(Stale.Message("The count"));
        change(count);
        await counts.UpdateAsync(count, ct);
        return StockCountDto.From(count);
    }
}

/// <summary>
/// Approves a closed count: its differences become one adjustment (shortages out, surpluses in at the average cost), which
/// is posted. When the adjustment cannot be posted (not enough stock left to take a shortage out) it stays a draft the
/// count remembers, and approving again posts it.
/// </summary>
public sealed record ApproveStockCountCommand(string Company, int Id, int Version) : ICommand<Result<StockCountDto>>;

public sealed class ApproveStockCountHandler(
    IRepository<StockCount> counts, IRepository<StockDocument> documents, IReadRepository<ItemCopy> items, StockPoster poster, ISender sender, IAccessScopes access,
    TimeProvider clock)
    : ICommandHandler<ApproveStockCountCommand, Result<StockCountDto>>
{
    public async ValueTask<Result<StockCountDto>> Handle(ApproveStockCountCommand command, CancellationToken ct)
    {
        var company = command.Company.Trim().ToUpperInvariant();
        if (await counts.FirstOrDefaultAsync(new StockCountSpec(company, command.Id), ct) is not { } count)
            return Result<StockCountDto>.NotFound("There is no such count.");
        if (count.Version != command.Version) return Result<StockCountDto>.Conflict(Stale.Message("The count"));
        if (count.Status != CountStatus.Review) return Result<StockCountDto>.Conflict($"{count.Number} is {count.Status.ToString().ToLowerInvariant()}; only a closed count is approved.");

        var number = count.Number;
        var warehouse = count.WarehouseCode;
        if (!count.Differences.Any())
        {
            count.Approved(null);
            await counts.UpdateAsync(count, ct);
            return StockCountDto.From(count);
        }

        var adjustmentId = count.AdjustmentId;
        if (adjustmentId is null)
        {
            var lines = await LinesOfAsync(count, ct);
            if (lines.Count > StockDocument.MaxLines)
                return Result<StockCountDto>.Conflict($"{number} has {lines.Count} lines of differences; an adjustment takes at most {StockDocument.MaxLines}. Count one location at a time.");

            var draft = StockDocument.Create(StockKind.Adjustment, company, warehouse, null, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), number,
                $"Stock count {number}", lines, access.UserId);
            if (await poster.CheckAsync(draft, ct) is { } refusal) return refusal.ToResult<StockCountDto>();
            await documents.AddAsync(draft, ct);
            count.AdjustmentMade(draft.Id);
            await counts.UpdateAsync(count, ct);
            adjustmentId = draft.Id;
        }

        var adjustment = await documents.FirstOrDefaultAsync(new StockDocumentSpec(company, adjustmentId.Value), ct);
        if (adjustment is null) return Result<StockCountDto>.NotFound("The adjustment made for this count is gone.");
        string postedNumber;
        if (adjustment.Status == StockStatus.Posted)
        {
            postedNumber = adjustment.Number!;
        }
        else
        {
            var posted = await sender.Send(new PostStockDocumentCommand(company, adjustment.Id, adjustment.Version), ct);
            if (!posted.IsSuccess) return posted.As<StockDocumentDto, StockCountDto>();
            postedNumber = posted.Value.Number!;
        }

        // The posting cleared what was tracked: read the count again to mark it.
        var again = await counts.FirstOrDefaultAsync(new StockCountSpec(company, command.Id), ct);
        if (again is null) return Result<StockCountDto>.NotFound("There is no such count.");
        again.Approved(postedNumber);
        await counts.UpdateAsync(again, ct);
        return StockCountDto.From(again);
    }

    /// <summary>One line per difference; serial numbers of one item and location (and one direction) share a line.</summary>
    private async Task<List<StockLineInput>> LinesOfAsync(StockCount count, CancellationToken ct)
    {
        var tracking = (await items.ListAsync(new ItemCopiesByCodesSpec([.. count.Lines.Select(l => l.ItemCode).Distinct()]), ct)).ToDictionary(i => i.Code, i => i.Tracking);
        List<StockLineInput> lines = [];
        foreach (var line in count.Differences.OrderBy(l => l.ItemCode, StringComparer.Ordinal).ThenBy(l => l.LocationCode, StringComparer.Ordinal).ThenBy(l => l.Lot, StringComparer.Ordinal))
        {
            if (tracking.GetValueOrDefault(line.ItemCode) == Tracking.Serial) continue; // grouped below
            lines.Add(tracking.GetValueOrDefault(line.ItemCode) == Tracking.Batch
                ? new StockLineInput(line.ItemCode, line.LocationCode, null, line.Difference, null, line.Lot, line.Difference > 0 ? line.ExpiryDate : null)
                : new StockLineInput(line.ItemCode, line.LocationCode, null, line.Difference, null));
        }
        foreach (var group in count.Differences.Where(l => tracking.GetValueOrDefault(l.ItemCode) == Tracking.Serial)
                     .GroupBy(l => (l.ItemCode, l.LocationCode, Found: l.Difference > 0)).OrderBy(g => g.Key.ItemCode, StringComparer.Ordinal).ThenBy(g => g.Key.LocationCode, StringComparer.Ordinal))
        {
            var serials = group.OrderBy(l => l.Lot, StringComparer.Ordinal).Select(l => l.Lot).ToList();
            lines.Add(new StockLineInput(group.Key.ItemCode, group.Key.LocationCode, null, group.Key.Found ? serials.Count : -serials.Count, null, null, null, string.Join('\n', serials)));
        }
        return lines;
    }
}
