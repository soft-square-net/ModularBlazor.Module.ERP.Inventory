using Ardalis.Result;
using soft.square.net.WebApi.SharedKernel;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;
using ModularBlazor.Module.ERP.Inventory.UseCases.Orders;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

/// <summary>Goods delivered against a Sales order: stock out at cost, cost of goods sold, and what Sales is told.</summary>
public sealed partial class StockTests
{
    private const string SalesOrder = "SO-2027-000001";

    /// <summary>The company, its items and warehouse, 10 pens in stock at 4 each, and an approved Sales order for 6 pens and 3 inks.</summary>
    private async Task SeedSalesOrderAsync(string tenant, string status = "Approved", int revision = 0, decimal pens = 10)
    {
        await SeedAsync(tenant);
        (await MakeAsync(tenant, StockKind.Receipt, "W1", null, Line("PEN", "MAIN", pens, 4m), Line("INK", "MAIN", 5, 1m))).IsSuccess.ShouldBeTrue();
        await using var context = database.For(tenant);
        context.Add(SalesOrderCopy.Create("HQ", SalesOrder, revision, status, "CUS", [(1, "PEN", 6m, 0m), (2, "INK", 3m, 0m)], 1));
        await context.SaveChangesAsync(Ct);
    }

    private async Task<Result<StockDocumentDto>> DeliverDraftAsync(string tenant, params StockLineInput[] lines)
    {
        await using var context = database.For(tenant);
        return await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Issue, "W1", null, Day, null, null, lines, "so-2027-000001"), Ct);
    }

    private async Task<SalesOrderCopy> SalesOrderAsync(string tenant)
    {
        await using var context = database.For(tenant);
        return (await new EfRepository<SalesOrderCopy>(context).FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec("HQ", SalesOrder), Ct))!;
    }

    [Fact]
    public async Task ADeliveryTakesStockAtCostBooksCostOfGoodsSoldAndTellsSales()
    {
        await SeedSalesOrderAsync("t-sale1");
        var draft = await DeliverDraftAsync("t-sale1", OrderLine(1, "PEN", 4));
        draft.IsSuccess.ShouldBeTrue(string.Join("; ", draft.Errors));
        draft.Value.OrderNumber.ShouldBe(SalesOrder);

        await using var context = database.For("t-sale1");
        var stock = new Stock(context);
        var posted = await stock.Post.Handle(new PostStockDocumentCommand("HQ", draft.Value.Id, draft.Value.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));

        var delivery = (OrderDeliveryPosted)stock.Published.Single(e => e.Type == InventoryEvents.OrderDelivery).Data;
        (delivery.OrderNumber, delivery.DocumentNumber, delivery.Reverses).ShouldBe((SalesOrder, posted.Value.Number, null));
        delivery.Lines.ShouldBe([new OrderDeliveryLine(1, "PEN", 4m, 4m)]);
        var request = RequestOf(stock.Published);
        request.Document.DocumentType.ShouldBe("goods-delivered");
        Amounts(request).ShouldBe(new Dictionary<string, decimal> { ["stock"] = -16m, ["cost-of-goods-sold"] = 16m }, ignoreOrder: true);

        (await SalesOrderAsync("t-sale1")).Lines.Single(l => l.LineNumber == 1).DeliveredQuantity.ShouldBe(4m);
        (await LevelAsync("t-sale1", "PEN")).Quantity.ShouldBe(6m);
    }

    [Fact]
    public async Task MoreThanOrderedIsRefusedAndTwoDraftsCannotTogetherPassTheOrder()
    {
        await SeedSalesOrderAsync("t-sale2");

        var tooMany = await DeliverDraftAsync("t-sale2", OrderLine(1, "PEN", 7)); // 6 ordered, no tolerance
        tooMany.IsSuccess.ShouldBeFalse();
        string.Join(" ", tooMany.Errors).ShouldContain("6 left to deliver");

        var first = await DeliverDraftAsync("t-sale2", OrderLine(1, "PEN", 4));
        var second = await DeliverDraftAsync("t-sale2", OrderLine(1, "PEN", 4)); // each fits alone
        first.IsSuccess.ShouldBeTrue();
        second.IsSuccess.ShouldBeTrue();
        (await PostAsync("t-sale2", first.Value)).IsSuccess.ShouldBeTrue();

        var late = await PostAsync("t-sale2", second.Value);
        late.IsSuccess.ShouldBeFalse();
        string.Join(" ", late.Errors).ShouldContain("2 left to deliver");
        (await SalesOrderAsync("t-sale2")).Lines.Single(l => l.LineNumber == 1).DeliveredQuantity.ShouldBe(4m);
    }

    [Fact]
    public async Task TooLittleStockRefusesTheDeliveryAndTheOrderStaysUndelivered()
    {
        await SeedSalesOrderAsync("t-sale3", pens: 2); // 6 ordered, 2 in stock

        var draft = await DeliverDraftAsync("t-sale3", OrderLine(1, "PEN", 5));
        draft.IsSuccess.ShouldBeTrue();
        var posted = await PostAsync("t-sale3", draft.Value);

        posted.IsSuccess.ShouldBeFalse();
        (await SalesOrderAsync("t-sale3")).Lines.Single(l => l.LineNumber == 1).DeliveredQuantity.ShouldBe(0m);
        (await LevelAsync("t-sale3", "PEN")).Quantity.ShouldBe(2m);
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Cancelled")]
    [InlineData("Submitted")] // never approved: revision 0
    public async Task AnOrderThatCannotBeDeliveredAgainstRefusesTheDelivery(string status)
    {
        await SeedSalesOrderAsync("t-sale-" + status, status);

        var draft = await DeliverDraftAsync("t-sale-" + status, OrderLine(1, "PEN", 1));

        draft.IsSuccess.ShouldBeFalse();
        string.Join(" ", draft.Errors).ShouldContain("cannot be delivered against it");
    }

    [Fact]
    public async Task ALineMustNameAnOrderLineOfTheSameItem()
    {
        await SeedSalesOrderAsync("t-sale4");

        var wrongItem = await DeliverDraftAsync("t-sale4", OrderLine(1, "INK", 1));
        var noLine = await DeliverDraftAsync("t-sale4", OrderLine(9, "PEN", 1));

        string.Join(" ", wrongItem.Errors).ShouldContain("is for PEN, not INK");
        string.Join(" ", noLine.Errors).ShouldContain("has no line 9");
        var unnamed = () => DeliverDraftAsync("t-sale4", Line("PEN", "MAIN", 1)); // names no order line
        (await Should.ThrowAsync<DomainException>(unnamed)).Message.ShouldContain("choose the order line");
    }

    [Fact]
    public async Task AnUnknownOrderIsNotFound()
    {
        await SeedAsync("t-sale5");
        await using var context = database.For("t-sale5");

        var result = await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Issue, "W1", null, Day, null, null, [OrderLine(1, "PEN", 1)], "SO-2027-999999"), Ct);

        result.Status.ShouldBe(ResultStatus.NotFound);
        string.Join(" ", result.Errors).ShouldContain("Orders arrive when Sales approves them");
    }

    [Fact]
    public async Task ADeliveryWhoseGoodsAreInvoicedIsNotReversedUntilACreditNoteCoversThem()
    {
        await SeedSalesOrderAsync("t-sale6b");
        var posted = await PostAsync("t-sale6b", (await DeliverDraftAsync("t-sale6b", OrderLine(1, "PEN", 6))).Value);
        posted.IsSuccess.ShouldBeTrue();
        await using (var context = database.For("t-sale6b")) // Sales told us four were invoiced
        {
            var copy = (await new EfRepository<SalesOrderCopy>(context).FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec("HQ", SalesOrder), Ct))!;
            copy.Apply(0, "Closed", "CUS", [(1, "PEN", 6m, 6m), (2, "INK", 3m, 0m)], 2, new Dictionary<int, decimal> { [1] = 4m });
            await context.SaveChangesAsync(Ct);
        }

        await using var read = database.For("t-sale6b");
        var refused = await new Stock(read).Reverse.Handle(new ReverseStockDocumentCommand("HQ", posted.Value.Id, posted.Value.Version, Day), Ct);

        refused.IsSuccess.ShouldBeFalse();
        string.Join(" ", refused.Errors).ShouldContain("4 invoiced");
        (await LevelAsync("t-sale6b", "PEN")).Quantity.ShouldBe(4m);
        (await SalesOrderAsync("t-sale6b")).Lines.Single(l => l.LineNumber == 1).InvoicedQuantity.ShouldBe(4m);
    }

    [Fact]
    public async Task ReversingADeliveryPutsStockBackAndTakesTheQuantityBackOffTheOrder()
    {
        await SeedSalesOrderAsync("t-sale6");
        var draft = await DeliverDraftAsync("t-sale6", OrderLine(1, "PEN", 6));
        var posted = await PostAsync("t-sale6", draft.Value);
        posted.IsSuccess.ShouldBeTrue();

        await using var context = database.For("t-sale6");
        var stock = new Stock(context);
        var reversed = await stock.Reverse.Handle(new ReverseStockDocumentCommand("HQ", posted.Value.Id, posted.Value.Version, Day), Ct);
        reversed.IsSuccess.ShouldBeTrue(string.Join("; ", reversed.Errors));

        var delivery = (OrderDeliveryPosted)stock.Published.Single(e => e.Type == InventoryEvents.OrderDelivery).Data;
        delivery.Reverses.ShouldBe(posted.Value.Number);
        delivery.Lines.ShouldBe([new OrderDeliveryLine(1, "PEN", -6m, 4m)]);
        RequestOf(stock.Published).Document.DocumentType.ShouldBe("goods-delivered");
        Amounts(RequestOf(stock.Published)).ShouldBe(new Dictionary<string, decimal> { ["stock"] = 24m, ["cost-of-goods-sold"] = -24m }, ignoreOrder: true);
        (await SalesOrderAsync("t-sale6")).Lines.Single(l => l.LineNumber == 1).DeliveredQuantity.ShouldBe(0m);
        (await LevelAsync("t-sale6", "PEN")).Quantity.ShouldBe(10m);
    }

    [Fact]
    public async Task ADeliveryAgainstTheLastApprovedLinesWorksWhileTheOrderIsBeingRevised()
    {
        await SeedSalesOrderAsync("t-sale7", "Draft", revision: 1);

        var draft = await DeliverDraftAsync("t-sale7", OrderLine(1, "PEN", 2));

        draft.IsSuccess.ShouldBeTrue(string.Join("; ", draft.Errors));
        (await PostAsync("t-sale7", draft.Value)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AReceiptStillTakesAPurchaseOrderAndAnIssueNeverTakesOne()
    {
        await SeedSalesOrderAsync("t-sale8");
        await using var context = database.For("t-sale8");
        context.Add(OrderCopy.Create("HQ", "PO-2027-000001", 0, "Approved", "SUP", "EGP", [(1, "PEN", 10m, 5m, 0m)], 1));
        await context.SaveChangesAsync(Ct);

        var issue = await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Issue, "W1", null, Day, null, null, [OrderLine(1, "PEN", 1)], "PO-2027-000001"), Ct);
        var transfer = await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Transfer, "W1", "W2", Day, null, null, [OrderLine(1, "PEN", 1)], SalesOrder), Ct);

        issue.IsSuccess.ShouldBeFalse(); // not a Sales order
        transfer.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task TheCopyFollowsSalesEventsAndKeepsLastApprovedLinesWhileItIsRevised()
    {
        await SeedSalesOrderAsync("t-sale9");
        await using var context = database.For("t-sale9");
        var handler = new SalesOrderChangedHandler(new EfRepository<SalesOrderCopy>(context));

        var line = (int number, string item, decimal quantity, decimal delivered) => new SalesOrderLineChanged(number, item, null, quantity, 1m, delivered);
        await handler.HandleAsync(Envelope(InventoryEvents.SalesOrderChanged, new SalesOrderChanged("HQ", SalesOrder, 0, "Approved", "CUS", "EGP", Day, null, 9m,
            [line(1, "PEN", 6, 2), line(2, "INK", 3, 0)], 5)), Ct);
        await context.SaveChangesAsync(Ct);
        await handler.HandleAsync(Envelope(InventoryEvents.SalesOrderChanged, new SalesOrderChanged("HQ", SalesOrder, 0, "Approved", "CUS", "EGP", Day, null, 9m, [], 4)), Ct); // older: ignored
        await context.SaveChangesAsync(Ct);
        // Revised: a draft again with the pen line cut, but goods still go out against the approved lines.
        await handler.HandleAsync(Envelope(InventoryEvents.SalesOrderChanged, new SalesOrderChanged("HQ", SalesOrder, 1, "Draft", "CUS", "EGP", Day, null, 3m, [line(2, "INK", 1, 0)], 6)), Ct);
        await context.SaveChangesAsync(Ct);

        var copy = await SalesOrderAsync("t-sale9");
        (copy.Status, copy.Revision, copy.IsDeliverable).ShouldBe(("Draft", 1, true));
        copy.Lines.Select(l => (l.LineNumber, l.Quantity, l.DeliveredQuantity)).ShouldBe([(1, 6m, 2m), (2, 3m, 0m)], ignoreOrder: true);
    }
}
