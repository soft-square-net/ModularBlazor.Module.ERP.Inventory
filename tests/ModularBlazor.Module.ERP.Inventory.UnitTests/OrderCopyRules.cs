using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using soft.square.net.WebApi.SharedKernel;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

public sealed class OrderCopyRules
{
    private static readonly (int, string, decimal, decimal, decimal)[] Lines = [(1, "PEN", 10m, 5m, 0m), (2, "INK", 4m, 2m, 0m)];

    private static OrderCopy Order(string status = "Approved", int revision = 0, int version = 1) =>
        OrderCopy.Create("HQ", "PO-1", revision, status, "SUP", "EGP", Lines, version);

    [Theory]
    [InlineData("Approved", 0, true)]
    [InlineData("PartlyReceived", 0, true)]
    [InlineData("Received", 0, true)]
    [InlineData("Draft", 0, false)]
    [InlineData("Submitted", 0, false)]
    [InlineData("Draft", 1, true)] // being revised: the last approved lines still take goods
    [InlineData("Submitted", 2, true)]
    [InlineData("Closed", 1, false)]
    [InlineData("Cancelled", 0, false)]
    public void GoodsAreReceivedAgainstApprovedOrdersAndOnesBeingRevised(string status, int revision, bool receivable) =>
        Order(status, revision).IsReceivable.ShouldBe(receivable);

    [Fact]
    public void AnOlderVersionChangesNothing()
    {
        var order = Order(version: 5);

        order.Apply(0, "Cancelled", "SUP", "EGP", [], version: 4);

        order.Status.ShouldBe("Approved");
    }

    [Fact]
    public void WhileBeingRevisedTheLastApprovedLinesStayAndOnlyTheReceivedQuantityFollows()
    {
        var order = Order();

        // The revision cuts PEN to 3 at a new price and drops INK; Purchasing counted 2 PEN received meanwhile.
        order.Apply(1, "Draft", "SUP", "EGP", [(1, "PEN", 3m, 9m, 2m)], version: 2);

        order.Lines.Select(l => (l.LineNumber, l.Quantity, l.UnitPrice, l.ReceivedQuantity)).ShouldBe([(1, 10m, 5m, 2m), (2, 4m, 2m, 0m)]);
        order.Status.ShouldBe("Draft");

        // Approved again: the new lines are the order.
        order.Apply(1, "Approved", "SUP", "EGP", [(1, "PEN", 3m, 9m, 2m)], version: 3);
        order.Lines.Select(l => (l.LineNumber, l.Quantity, l.UnitPrice)).ShouldBe([(1, 3m, 9m)]);
    }

    [Fact]
    public void AReceiptAndItsReversalMoveTheReceivedQuantity()
    {
        var order = Order();

        order.Receive(1, 6m);
        order.Receive(1, -2m);
        order.Receive(7, 1m); // no such line: nothing happens

        order.Lines.Single(l => l.LineNumber == 1).ReceivedQuantity.ShouldBe(4m);
    }

    private static StockLineInput Input(int? orderLine) => new("PEN", "MAIN", null, 2, 5m, OrderLine: orderLine);

    [Fact]
    public void AReceiptAgainstAnOrderNamesAnOrderLineOnEachLine()
    {
        var document = StockDocument.Create(StockKind.Receipt, "HQ", "W1", null, new DateOnly(2027, 3, 15), null, null, [Input(1)], "mona", "po-1");

        (document.OrderNumber, document.Lines[0].OrderLine).ShouldBe(("PO-1", 1));
        Should.Throw<DomainException>(() => StockDocument.Create(StockKind.Receipt, "HQ", "W1", null, new DateOnly(2027, 3, 15), null, null, [Input(null)], "mona", "PO-1"))
            .Message.ShouldContain("choose the order line");
    }

    [Fact]
    public void OnlyADocumentAgainstAnOrderHasOrderLines()
    {
        Should.Throw<DomainException>(() => StockDocument.Create(StockKind.Receipt, "HQ", "W1", null, new DateOnly(2027, 3, 15), null, null, [Input(1)], "mona"))
            .Message.ShouldContain("only a document against an order");
        Should.Throw<DomainException>(() => StockDocument.Create(StockKind.Adjustment, "HQ", "W1", null, new DateOnly(2027, 3, 15), null, null, [new("PEN", "MAIN", null, 1, null)], "mona", "PO-1"))
            .Message.ShouldContain("Only a receipt");
        StockDocument.Create(StockKind.Issue, "HQ", "W1", null, new DateOnly(2027, 3, 15), null, null, [new("PEN", "MAIN", null, 2, null, OrderLine: 1)], "mona", "SO-1").OrderNumber.ShouldBe("SO-1"); // a delivery
    }

    [Fact]
    public void AReversalKeepsTheOrderAndItsLines()
    {
        var receipt = StockDocument.Create(StockKind.Receipt, "HQ", "W1", null, new DateOnly(2027, 3, 15), null, null, [Input(2)], "mona", "PO-1");

        var reversal = StockDocument.CreateReversal(receipt, "REV-1", new DateOnly(2027, 3, 16), "mona", DateTimeOffset.UtcNow);

        (reversal.OrderNumber, reversal.Lines[0].OrderLine).ShouldBe(("PO-1", 2));
    }
}
