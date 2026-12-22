using Ardalis.Result;
using soft.square.net.WebApi.SharedKernel;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;
using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

/// <summary>Goods received against a Purchasing order: the order's price, the tolerance, and what Purchasing and Finance are told.</summary>
public sealed partial class StockTests
{
    private async Task SeedOrderAsync(string tenant, string status = "Approved", int revision = 0, decimal tolerance = 10)
    {
        await SeedAsync(tenant);
        await using var context = database.For(tenant);
        context.Add(OrderCopy.Create("HQ", "PO-2027-000001", revision, status, "SUP", "EGP", [(1, "PEN", 10m, 5m, 0m), (2, "INK", 4m, 2m, 0m)], 1));
        context.Add(OrderTolerance.Create("HQ", tolerance, 1));
        await context.SaveChangesAsync(Ct);
    }

    private static StockLineInput OrderLine(int line, string item, decimal quantity, decimal? cost = null) =>
        new(item, "MAIN", null, quantity, cost, OrderLine: line);

    private async Task<Result<StockDocumentDto>> ReceiveAsync(string tenant, params StockLineInput[] lines)
    {
        await using var context = database.For(tenant);
        return await new Stock(context).Create.Handle(
            new CreateStockDocumentCommand("HQ", StockKind.Receipt, "W1", null, Day, null, null, lines, "po-2027-000001"), Ct);
    }

    private async Task<OrderCopy> OrderAsync(string tenant)
    {
        await using var context = database.For(tenant);
        return (await new EfRepository<OrderCopy>(context).FirstOrDefaultAsync(new OrderCopyByNumberSpec("HQ", "PO-2027-000001"), Ct))!;
    }

    [Fact]
    public async Task AReceiptAgainstAnOrderTakesTheOrdersPriceAndTellsPurchasingAndFinance()
    {
        await SeedOrderAsync("t-order1");
        var draft = await ReceiveAsync("t-order1", OrderLine(1, "PEN", 6, cost: 99m)); // the typed cost is ignored

        draft.IsSuccess.ShouldBeTrue(string.Join("; ", draft.Errors));
        (draft.Value.OrderNumber, draft.Value.Lines[0].UnitCost, draft.Value.Lines[0].OrderLine).ShouldBe(("PO-2027-000001", 5m, 1));

        await using var context = database.For("t-order1");
        var stock = new Stock(context);
        var posted = await stock.Post.Handle(new PostStockDocumentCommand("HQ", draft.Value.Id, draft.Value.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));

        var receipt = (OrderReceiptPosted)stock.Published.Single(e => e.Type == InventoryEvents.OrderReceipt).Data;
        (receipt.OrderNumber, receipt.DocumentNumber, receipt.Reverses).ShouldBe(("PO-2027-000001", posted.Value.Number, null));
        receipt.Lines.ShouldBe([new OrderReceiptLine(1, "PEN", 6m, 5m)]);
        var request = RequestOf(stock.Published);
        request.Document.DocumentType.ShouldBe("goods-received");
        Amounts(request).ShouldBe(new Dictionary<string, decimal> { ["stock"] = 30m, ["goods-received"] = -30m }, ignoreOrder: true);

        (await OrderAsync("t-order1")).Lines.Single(l => l.LineNumber == 1).ReceivedQuantity.ShouldBe(6m);
    }

    [Fact]
    public async Task MoreThanOrderedIsRefusedBeyondTheToleranceAndAllowedWithinIt()
    {
        await SeedOrderAsync("t-order2", tolerance: 10); // 10 ordered: up to 11

        var tooMany = await ReceiveAsync("t-order2", OrderLine(1, "PEN", 12));
        tooMany.IsSuccess.ShouldBeFalse();
        string.Join(" ", tooMany.Errors).ShouldContain("11 left to receive");

        var within = await ReceiveAsync("t-order2", OrderLine(1, "PEN", 11));
        within.IsSuccess.ShouldBeTrue(string.Join("; ", within.Errors));
        (await PostAsync("t-order2", within.Value)).IsSuccess.ShouldBeTrue();

        // Everything is in now: another unit is refused, and the second draft cannot slip past a first that was posted meanwhile.
        (await ReceiveAsync("t-order2", OrderLine(1, "PEN", 1))).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task TwoDraftsCannotTogetherReceiveMoreThanTheOrderAllows()
    {
        await SeedOrderAsync("t-order3", tolerance: 0);
        var first = await ReceiveAsync("t-order3", OrderLine(1, "PEN", 7));
        var second = await ReceiveAsync("t-order3", OrderLine(1, "PEN", 7)); // each fits alone
        first.IsSuccess.ShouldBeTrue();
        second.IsSuccess.ShouldBeTrue();

        (await PostAsync("t-order3", first.Value)).IsSuccess.ShouldBeTrue();
        var late = await PostAsync("t-order3", second.Value);

        late.IsSuccess.ShouldBeFalse();
        string.Join(" ", late.Errors).ShouldContain("3 left to receive");
        (await OrderAsync("t-order3")).Lines.Single(l => l.LineNumber == 1).ReceivedQuantity.ShouldBe(7m);
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Cancelled")]
    [InlineData("Submitted")] // never approved: revision 0
    public async Task AnOrderThatCannotBeReceivedAgainstRefusesTheReceipt(string status)
    {
        await SeedOrderAsync("t-order-" + status, status);

        var draft = await ReceiveAsync("t-order-" + status, OrderLine(1, "PEN", 1));

        draft.IsSuccess.ShouldBeFalse();
        string.Join(" ", draft.Errors).ShouldContain("cannot be received against it");
    }

    [Fact]
    public async Task ARevisedOrderStillTakesGoodsAgainstItsLastApprovedLines()
    {
        await SeedOrderAsync("t-order4", "Draft", revision: 1);

        var draft = await ReceiveAsync("t-order4", OrderLine(2, "INK", 2));

        draft.IsSuccess.ShouldBeTrue(string.Join("; ", draft.Errors));
    }

    [Fact]
    public async Task TheWrongOrderLineItemOrAnUnknownOrderIsRefused()
    {
        await SeedOrderAsync("t-order5");

        string.Join(" ", (await ReceiveAsync("t-order5", OrderLine(1, "INK", 1))).Errors).ShouldContain("is for PEN");
        string.Join(" ", (await ReceiveAsync("t-order5", OrderLine(9, "PEN", 1))).Errors).ShouldContain("has no line 9");

        await using var context = database.For("t-order5");
        var unknown = await new Stock(context).Create.Handle(
            new CreateStockDocumentCommand("HQ", StockKind.Receipt, "W1", null, Day, null, null, [OrderLine(1, "PEN", 1)], "PO-NONE"), Ct);
        unknown.Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task ReversingAnOrderReceiptTakesTheQuantityBackAndTellsPurchasing()
    {
        await SeedOrderAsync("t-order6");
        var draft = await ReceiveAsync("t-order6", OrderLine(1, "PEN", 6));
        var posted = await PostAsync("t-order6", draft.Value);

        await using var context = database.For("t-order6");
        var stock = new Stock(context);
        var reversal = await stock.Reverse.Handle(new ReverseStockDocumentCommand("HQ", posted.Value.Id, posted.Value.Version, Day), Ct);

        reversal.IsSuccess.ShouldBeTrue(string.Join("; ", reversal.Errors) + reversal.Status);
        var receipt = (OrderReceiptPosted)stock.Published.Single(e => e.Type == InventoryEvents.OrderReceipt).Data;
        receipt.Reverses.ShouldBe(posted.Value.Number);
        receipt.Lines.ShouldBe([new OrderReceiptLine(1, "PEN", -6m, 5m)]);
        RequestOf(stock.Published).Document.DocumentType.ShouldBe("goods-received");
        (await OrderAsync("t-order6")).Lines.Single(l => l.LineNumber == 1).ReceivedQuantity.ShouldBe(0m);
    }

    [Fact]
    public async Task OnlyAReceiptOrAnIssueNamesAnOrder()
    {
        await SeedOrderAsync("t-order7");
        await using var context = database.For("t-order7");

        var create = () => new Stock(context).Create.Handle(
            new CreateStockDocumentCommand("HQ", StockKind.Adjustment, "W1", null, Day, null, null, [new StockLineInput("PEN", "MAIN", null, 1, null, OrderLine: 1)], "PO-2027-000001"), Ct).AsTask();

        (await Should.ThrowAsync<DomainException>(create)).Message.ShouldContain("Only a receipt");
    }
}
