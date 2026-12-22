using Ardalis.Result;
using soft.square.net.WebApi.SharedKernel;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;
using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

/// <summary>Goods a customer sent back: a receipt against the Sales order, at the cost they went out at.</summary>
public sealed partial class StockTests
{
    private async Task<Result<StockDocumentDto>> ReturnDraftAsync(string tenant, params StockLineInput[] lines)
    {
        await using var context = database.For(tenant);
        return await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Receipt, "W1", null, Day, null, null, lines, "so-2027-000001"), Ct);
    }

    /// <summary>Six pens are delivered (at 4 each), so there is something to take back.</summary>
    private async Task SeedDeliveredAsync(string tenant)
    {
        await SeedSalesOrderAsync(tenant);
        (await PostAsync(tenant, (await DeliverDraftAsync(tenant, OrderLine(1, "PEN", 6))).Value)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AReturnPutsTheGoodsBackAtTheirCostTakesCostOfGoodsSoldBackAndTellsSales()
    {
        await SeedDeliveredAsync("t-ret1");
        var draft = await ReturnDraftAsync("t-ret1", OrderLine(1, "PEN", 2) with { UnitCost = 99m }); // the typed cost is not used
        draft.IsSuccess.ShouldBeTrue(string.Join("; ", draft.Errors));
        draft.Value.CustomerReturn.ShouldBeTrue();
        draft.Value.Lines.Single().UnitCost.ShouldBe(4m);

        await using var context = database.For("t-ret1");
        var stock = new Stock(context);
        var posted = await stock.Post.Handle(new PostStockDocumentCommand("HQ", draft.Value.Id, draft.Value.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));

        var delivery = (OrderDeliveryPosted)stock.Published.Single(e => e.Type == InventoryEvents.OrderDelivery).Data;
        delivery.Lines.ShouldBe([new OrderDeliveryLine(1, "PEN", -2m, 4m)]);
        delivery.Reverses.ShouldBeNull();
        var request = RequestOf(stock.Published);
        request.Document.DocumentType.ShouldBe("goods-returned");
        Amounts(request).ShouldBe(new Dictionary<string, decimal> { ["stock"] = 8m, ["cost-of-goods-sold"] = -8m }, ignoreOrder: true);

        var line = (await SalesOrderAsync("t-ret1")).Lines.Single(l => l.LineNumber == 1);
        (line.DeliveredQuantity, line.DeliveredValue).ShouldBe((4m, 16m));
        (await LevelAsync("t-ret1", "PEN")).Quantity.ShouldBe(6m);
    }

    [Fact]
    public async Task AReturnTakesBackAtMostWhatWasDelivered()
    {
        await SeedDeliveredAsync("t-ret2");

        var tooMany = await ReturnDraftAsync("t-ret2", OrderLine(1, "PEN", 7));

        tooMany.IsSuccess.ShouldBeFalse();
        string.Join(" ", tooMany.Errors).ShouldContain("6 delivered");
    }

    [Fact]
    public async Task GoodsThatAreStillInvoicedAreNotTakenBackUntilACreditNoteCoversThem()
    {
        await SeedDeliveredAsync("t-ret3");
        await using (var context = database.For("t-ret3")) // Sales told us four were invoiced
        {
            var copy = (await new EfRepository<SalesOrderCopy>(context).FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec("HQ", SalesOrder), Ct))!;
            copy.Apply(0, "Closed", "CUS", [(1, "PEN", 6m, 6m), (2, "INK", 3m, 0m)], 3, new Dictionary<int, decimal> { [1] = 4m });
            await context.SaveChangesAsync(Ct);
        }

        var refused = await ReturnDraftAsync("t-ret3", OrderLine(1, "PEN", 3)); // would leave 3 delivered, 4 invoiced
        var fine = await ReturnDraftAsync("t-ret3", OrderLine(1, "PEN", 2));    // leaves 4

        refused.IsSuccess.ShouldBeFalse();
        string.Join(" ", refused.Errors).ShouldContain("Credit the invoice first");
        fine.IsSuccess.ShouldBeTrue(string.Join("; ", fine.Errors));
    }

    [Fact]
    public async Task ReversingAReturnTakesTheGoodsOutAgainAndRestoresTheDeliveredQuantity()
    {
        await SeedDeliveredAsync("t-ret4");
        var posted = await PostAsync("t-ret4", (await ReturnDraftAsync("t-ret4", OrderLine(1, "PEN", 2))).Value);
        posted.IsSuccess.ShouldBeTrue();

        await using var context = database.For("t-ret4");
        var stock = new Stock(context);
        var reversed = await stock.Reverse.Handle(new ReverseStockDocumentCommand("HQ", posted.Value.Id, posted.Value.Version, Day), Ct);

        reversed.IsSuccess.ShouldBeTrue(string.Join("; ", reversed.Errors));
        var delivery = (OrderDeliveryPosted)stock.Published.Single(e => e.Type == InventoryEvents.OrderDelivery).Data;
        delivery.Lines.ShouldBe([new OrderDeliveryLine(1, "PEN", 2m, 4m)]);
        RequestOf(stock.Published).Document.DocumentType.ShouldBe("goods-returned");
        (await SalesOrderAsync("t-ret4")).Lines.Single(l => l.LineNumber == 1).DeliveredQuantity.ShouldBe(6m);
        (await LevelAsync("t-ret4", "PEN")).Quantity.ShouldBe(4m);
    }

    [Fact]
    public async Task AReturnAgainstAnUnknownOrderIsNotFoundAndAPurchaseReceiptIsNotAReturn()
    {
        await SeedSalesOrderAsync("t-ret5");
        await using var context = database.For("t-ret5");
        context.Add(OrderCopy.Create("HQ", "PO-2027-000001", 0, "Approved", "SUP", "EGP", [(1, "PEN", 10m, 5m, 0m)], 1));
        await context.SaveChangesAsync(Ct);
        var stock = new Stock(context);

        var unknown = await stock.Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Receipt, "W1", null, Day, null, null, [OrderLine(1, "PEN", 1)], "XX-1"), Ct);
        var purchase = await stock.Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Receipt, "W1", null, Day, null, null, [OrderLine(1, "PEN", 1)], "po-2027-000001"), Ct);

        unknown.Status.ShouldBe(ResultStatus.NotFound);
        purchase.IsSuccess.ShouldBeTrue(string.Join("; ", purchase.Errors));
        purchase.Value.CustomerReturn.ShouldBeFalse();
    }
}
