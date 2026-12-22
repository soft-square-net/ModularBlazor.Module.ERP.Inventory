using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

public sealed class SalesOrderCopyRules
{
    private static readonly (int, string, decimal, decimal)[] Lines = [(1, "PEN", 6m, 0m), (2, "INK", 3m, 0m)];

    private static SalesOrderCopy Order(string status = "Approved", int revision = 0, int version = 1) =>
        SalesOrderCopy.Create("HQ", "SO-1", revision, status, "CUS", Lines, version);

    [Theory]
    [InlineData("Approved", 0, true)]
    [InlineData("Draft", 0, false)]
    [InlineData("Submitted", 0, false)]
    [InlineData("Draft", 1, true)] // being revised: the last approved lines still go out
    [InlineData("Submitted", 2, true)]
    [InlineData("Closed", 0, false)] // closed, by hand or by delivering everything
    [InlineData("Closed", 1, false)]
    [InlineData("Cancelled", 0, false)]
    public void GoodsGoOutAgainstApprovedOrdersAndOnesBeingRevised(string status, int revision, bool deliverable) =>
        Order(status, revision).IsDeliverable.ShouldBe(deliverable);

    [Fact]
    public void AnOlderVersionChangesNothing()
    {
        var order = Order(version: 5);

        order.Apply(0, "Cancelled", "CUS", [(1, "PEN", 99m, 0m)], 4);

        (order.Status, order.Lines[0].Quantity).ShouldBe(("Approved", 6m));
    }

    [Fact]
    public void ADeliveryMovesTheDeliveredQuantityAndItsReversalTakesItBack()
    {
        var order = Order();

        order.Deliver(1, 4m);
        order.Deliver(1, -1m);
        order.Deliver(9, 5m); // no such line: nothing happens

        order.Lines.Single(l => l.LineNumber == 1).DeliveredQuantity.ShouldBe(3m);
    }

    [Fact]
    public void ANewVersionTakesSalesDeliveredQuantityAsTheTotal()
    {
        var order = Order();
        order.Deliver(1, 4m);

        order.Apply(0, "Approved", "CUS", [(1, "PEN", 6m, 4m), (2, "INK", 3m, 1m)], 2);

        order.Lines.Select(l => l.DeliveredQuantity).ShouldBe([4m, 1m]);
    }

    [Fact]
    public void WhileTheOrderIsRevisedTheApprovedLinesStayAndOnlyWhatWasDeliveredFollows()
    {
        var order = Order();

        order.Apply(1, "Draft", "CUS", [(2, "INK", 1m, 2m)], 2); // the revision dropped line 1 and cut line 2

        order.Lines.Select(l => (l.LineNumber, l.Quantity, l.DeliveredQuantity)).ShouldBe([(1, 6m, 0m), (2, 3m, 2m)]);
        order.IsDeliverable.ShouldBeTrue();
    }
}
