using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Infrastructure.Data;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;
using ModularBlazor.Module.ERP.Inventory.UseCases.Reports;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

/// <summary>The stock value from the moves, for any date: what the period close compares with the ledger.</summary>
public sealed partial class StockTests
{
    private async Task<StockValueReport> ValueAsync(string tenant, DateOnly asOf, string? warehouse = null)
    {
        await using var context = database.For(tenant);
        var handler = new StockValueHandler(new StockValueData(context), new EfRepository<ItemCopy>(context),
            new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies()));
        var report = await handler.Handle(new StockValueQuery("HQ", asOf, warehouse, null), Ct);
        report.IsSuccess.ShouldBeTrue(string.Join("; ", report.Errors));
        return report.Value;
    }

    [Fact]
    public async Task TheValueIsWhatReceiptsBroughtLessWhatWentOutAtTheAverageCost()
    {
        const string tenant = "t-value1";
        await SeedAsync(tenant);
        (await MakeAsync(tenant, StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, cost: 5m))).IsSuccess.ShouldBeTrue();
        (await MakeAsync(tenant, StockKind.Receipt, "W2", null, Line("INK", "MAIN", 4, cost: 2m))).IsSuccess.ShouldBeTrue();
        (await MakeAsync(tenant, StockKind.Issue, "W1", null, Line("PEN", "MAIN", 4))).IsSuccess.ShouldBeTrue();

        var report = await ValueAsync(tenant, Day);

        report.Currency.ShouldBe("EGP");
        report.TotalValue.ShouldBe(38m); // 6 pens at 5 and 4 inks at 2
        report.Warehouses.ToDictionary(w => w.WarehouseCode, w => w.Value).ShouldBe(new Dictionary<string, decimal> { ["W1"] = 30m, ["W2"] = 8m }, ignoreOrder: true);
        var pens = report.Lines.Single(l => l.ItemCode == "PEN");
        (pens.Quantity, pens.AverageCost, pens.Value, pens.ItemNameEn).ShouldBe((6m, 5m, 30m, "Pen"));
        report.ReceivedValue.ShouldBe(0m); // none of the receipts was against an order
    }

    [Fact]
    public async Task AnEarlierDateLeavesOutWhatCameLater()
    {
        const string tenant = "t-value2";
        await SeedAsync(tenant);
        (await MakeAsync(tenant, StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, cost: 5m))).IsSuccess.ShouldBeTrue();

        (await ValueAsync(tenant, Day.AddDays(-1))).Lines.ShouldBeEmpty();
        (await ValueAsync(tenant, Day)).TotalValue.ShouldBe(50m);
        (await ValueAsync(tenant, Day, "W2")).Lines.ShouldBeEmpty();
    }

    [Fact]
    public async Task ABatchAndALocationAreEachALine()
    {
        const string tenant = "t-value3";
        await SeedAsync(tenant);
        (await MakeAsync(tenant, StockKind.Receipt, "W1", null,
            Line("PEN", "A1", 3, cost: 5m), Line("PEN", "MAIN", 2, cost: 5m))).IsSuccess.ShouldBeTrue();

        var report = await ValueAsync(tenant, Day);

        report.Lines.Where(l => l.ItemCode == "PEN").ToDictionary(l => l.LocationCode, l => l.Quantity)
            .ShouldBe(new Dictionary<string, decimal> { ["A1"] = 3m, ["MAIN"] = 2m }, ignoreOrder: true);
        report.TotalValue.ShouldBe(25m);
    }

    [Fact]
    public async Task OnlyReceiptsAgainstAnOrderCountAsReceivedAndTheirReversalTakesThemBack()
    {
        const string tenant = "t-value4";
        await SeedOrderAsync(tenant);
        var draft = await ReceiveAsync(tenant, OrderLine(1, "PEN", 6));
        var posted = await PostAsync(tenant, draft.Value);
        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));
        (await MakeAsync(tenant, StockKind.Receipt, "W1", null, Line("INK", "MAIN", 5, cost: 3m))).IsSuccess.ShouldBeTrue(); // not against an order

        var report = await ValueAsync(tenant, Day);
        (report.TotalValue, report.ReceivedValue).ShouldBe((45m, 30m));

        await using (var context = database.For(tenant))
        {
            var reversed = await new Stock(context).Reverse.Handle(new ReverseStockDocumentCommand("HQ", posted.Value.Id, posted.Value.Version, Day), Ct);
            reversed.IsSuccess.ShouldBeTrue(string.Join("; ", reversed.Errors));
        }
        report = await ValueAsync(tenant, Day);
        (report.TotalValue, report.ReceivedValue).ShouldBe((15m, 0m));
    }
}
