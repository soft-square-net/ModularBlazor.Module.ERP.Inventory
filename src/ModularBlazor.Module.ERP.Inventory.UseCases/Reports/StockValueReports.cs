using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Reports;

/// <summary>What the moves up to a date add up to for one item at one place: quantity and value (signed sums).</summary>
/// <param name="Lot">The batch code or serial number; empty for an item that is not tracked.</param>
public sealed record StockValueRow(string Item, string Warehouse, string Location, string Lot, DateOnly? Expiry, decimal Quantity, decimal Value);

/// <summary>Reads the moves. The report is computed from them for any date, so nothing is stored for it.</summary>
public interface IStockValueData
{
    /// <summary>Rows with a quantity or a value, by warehouse, item, location and lot, for the moves dated up to <paramref name="asOf"/>.</summary>
    Task<IReadOnlyList<StockValueRow>> RowsAsync(string company, DateOnly asOf, string? warehouse, string? item, CancellationToken ct);

    /// <summary>The value of every receipt (and its reversals) dated up to <paramref name="asOf"/>: what was credited to goods received.</summary>
    Task<decimal> ReceivedValueAsync(string company, DateOnly asOf, CancellationToken ct);
}

public sealed record StockValueLine(
    string ItemCode, string ItemNameEn, string ItemNameAr, string UnitCode, string WarehouseCode, string LocationCode, string? Lot, DateOnly? Expiry,
    decimal Quantity, decimal AverageCost, decimal Value);

public sealed record WarehouseValue(string WarehouseCode, decimal Value);

/// <param name="Currency">The company's currency, which every value is in.</param>
/// <param name="TotalValue">What the stock is worth at the date; Finance's inventory control accounts hold the same.</param>
/// <param name="ReceivedValue">What receipts brought in up to the date; the goods received account is credited with it until bills clear it.</param>
public sealed record StockValueReport(
    string CompanyCode, DateOnly AsOf, string Currency, IReadOnlyList<StockValueLine> Lines, IReadOnlyList<WarehouseValue> Warehouses, decimal TotalValue,
    decimal ReceivedValue);

/// <summary>The two numbers the period close compares with the ledger.</summary>
public sealed record StockValueTotals(string CompanyCode, DateOnly AsOf, string Currency, decimal StockValue, decimal ReceivedValue);

public sealed record StockValueQuery(string Company, DateOnly AsOf, string? Warehouse, string? Item) : IQuery<Result<StockValueReport>>;

public sealed class StockValueHandler(IStockValueData data, IReadRepository<ItemCopy> items, CompanyDirectory companies)
    : IQueryHandler<StockValueQuery, Result<StockValueReport>>
{
    public async ValueTask<Result<StockValueReport>> Handle(StockValueQuery query, CancellationToken ct)
    {
        var found = await companies.FindAsync(query.Company, ct);
        if (!found.IsSuccess) return found.As<Core.CompanyAggregate.CompanyCopy, StockValueReport>();
        var company = found.Value.Code;
        var warehouse = string.IsNullOrWhiteSpace(query.Warehouse) ? null : query.Warehouse.Trim().ToUpperInvariant();
        var item = string.IsNullOrWhiteSpace(query.Item) ? null : query.Item.Trim().ToUpperInvariant();

        var rows = await data.RowsAsync(company, query.AsOf, warehouse, item, ct);
        var known = (await items.ListAsync(new ItemCopiesByCodesSpec([.. rows.Select(r => r.Item).Distinct()]), ct)).ToDictionary(i => i.Code);
        var lines = rows
            .OrderBy(r => r.Warehouse, StringComparer.Ordinal).ThenBy(r => r.Item, StringComparer.Ordinal).ThenBy(r => r.Location, StringComparer.Ordinal).ThenBy(r => r.Lot, StringComparer.Ordinal)
            .Select(r =>
            {
                known.TryGetValue(r.Item, out var i);
                return new StockValueLine(
                    r.Item, i?.NameEn ?? r.Item, i?.NameAr ?? r.Item, i?.UnitCode ?? "", r.Warehouse, r.Location, r.Lot.Length == 0 ? null : r.Lot, r.Expiry, r.Quantity,
                    r.Quantity == 0 ? 0m : decimal.Round(r.Value / r.Quantity, 6), r.Value);
            }).ToList();
        return new StockValueReport(
            company, query.AsOf, found.Value.BaseCurrency, lines,
            [.. lines.GroupBy(l => l.WarehouseCode).Select(g => new WarehouseValue(g.Key, g.Sum(l => l.Value)))], lines.Sum(l => l.Value),
            warehouse is null && item is null ? await data.ReceivedValueAsync(company, query.AsOf, ct) : 0m);
    }
}

/// <summary>The totals only, for Finance's period close (the whole company, whatever the warehouse).</summary>
public sealed record StockValueTotalsQuery(string Company, DateOnly AsOf) : IQuery<Result<StockValueTotals>>;

public sealed class StockValueTotalsHandler(IStockValueData data, CompanyDirectory companies) : IQueryHandler<StockValueTotalsQuery, Result<StockValueTotals>>
{
    public async ValueTask<Result<StockValueTotals>> Handle(StockValueTotalsQuery query, CancellationToken ct)
    {
        var found = await companies.FindAsync(query.Company, ct);
        if (!found.IsSuccess) return found.As<Core.CompanyAggregate.CompanyCopy, StockValueTotals>();
        var company = found.Value.Code;
        var rows = await data.RowsAsync(company, query.AsOf, null, null, ct);
        return new StockValueTotals(company, query.AsOf, found.Value.BaseCurrency, rows.Sum(r => r.Value), await data.ReceivedValueAsync(company, query.AsOf, ct));
    }
}

public sealed record ExportDto(string FileName, byte[] Content);

/// <summary>The report as an Excel workbook, in Arabic (right to left) or English.</summary>
public sealed record ExportStockValueQuery(string Company, DateOnly AsOf, string? Warehouse, string? Item, bool Arabic) : IQuery<Result<ExportDto>>;

public sealed class ExportStockValueHandler(ISender sender) : IQueryHandler<ExportStockValueQuery, Result<ExportDto>>
{
    public async ValueTask<Result<ExportDto>> Handle(ExportStockValueQuery query, CancellationToken ct)
    {
        var made = await sender.Send(new StockValueQuery(query.Company, query.AsOf, query.Warehouse, query.Item), ct);
        if (!made.IsSuccess) return made.As<StockValueReport, ExportDto>();
        var report = made.Value;
        string T(string en, string ar) => query.Arabic ? ar : en;
        var rows = new List<object?[]>
        {
            new object?[]
            {
                T("Warehouse", "المستودع"), T("Item", "الصنف"), T("Name", "الاسم"), T("Location", "الموقع"), T("Batch or serial", "التشغيلة أو المسلسل"),
                T("Expiry", "الانتهاء"), T("Quantity", "الكمية"), T("Average cost", "متوسط التكلفة"), T("Value", "القيمة")
            }
        };
        rows.AddRange(report.Lines.Select(l => new object?[]
        {
            l.WarehouseCode, l.ItemCode, query.Arabic ? l.ItemNameAr : l.ItemNameEn, l.LocationCode, l.Lot, l.Expiry?.ToString("yyyy-MM-dd"), l.Quantity, l.AverageCost, l.Value
        }));
        rows.AddRange(report.Warehouses.Select(w => new object?[] { T("Total of", "إجمالي") + " " + w.WarehouseCode, null, null, null, null, null, null, null, w.Value }));
        rows.Add([T("Total", "الإجمالي"), null, null, null, null, null, null, null, report.TotalValue]);
        return new ExportDto($"stock-value-{report.CompanyCode}-{report.AsOf:yyyyMMdd}.xlsx", SheetWriter.Write(rows, query.Arabic));
    }
}
