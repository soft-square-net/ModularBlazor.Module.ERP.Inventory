using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

public sealed class StockRules
{
    private static readonly DateOnly Day = new(2027, 3, 15);

    private static StockLineInput Line(string item = "pen", string location = "main", decimal? quantity = 1, decimal? cost = null, string? to = null) =>
        new(item, location, to, quantity, cost);

    private static StockDocument Make(StockKind kind, string? toWarehouse = null, params StockLineInput[] lines) =>
        StockDocument.Create(kind, "HQ", "w1", toWarehouse, Day, "ref", null, lines, "mona");

    [Fact]
    public void CodesAreTidiedAndNothingIsPosted()
    {
        var document = Make(StockKind.Receipt, null, Line(cost: 2.5m));

        (document.WarehouseCode, document.Status, document.Number).ShouldBe(("W1", StockStatus.Draft, null));
        document.Lines.Single().ShouldSatisfyAllConditions(l => l.ItemCode.ShouldBe("PEN"), l => l.LocationCode.ShouldBe("MAIN"));
    }

    [Theory]
    [InlineData(StockKind.Receipt, 0, 1.0, "not zero")]
    [InlineData(StockKind.Receipt, -1, 1.0, "above zero")]
    [InlineData(StockKind.Issue, -1, null, "above zero")]
    [InlineData(StockKind.Receipt, 1, null, "cost of one unit")]
    [InlineData(StockKind.Receipt, 1, -1.0, "not negative")]
    [InlineData(StockKind.Issue, 1, 2.0, "only given for stock that comes in")]
    [InlineData(StockKind.Adjustment, -1, 2.0, "only given for stock that comes in")]
    [InlineData(StockKind.Receipt, 1.00001, 1.0, "4 decimals")]
    public void ALineBreakingTheRulesOfItsKindIsRefused(StockKind kind, double quantity, double? cost, string message)
    {
        var line = Line(quantity: (decimal)quantity, cost: cost is null ? null : (decimal)cost);

        Should.Throw<DomainException>(() => Make(kind, null, line)).Message.ShouldContain(message);
    }

    [Fact]
    public void AnAdjustmentTakesBothSignsAndAnAddedLineMayLeaveTheCostOut()
    {
        var document = Make(StockKind.Adjustment, null, Line(quantity: 3), Line(quantity: -2));

        document.Lines.Select(l => (l.Quantity, l.UnitCost)).ShouldBe([(3m, (decimal?)null), (-2m, null)]);
    }

    [Fact]
    public void OnlyATransferNamesWhereItGoes()
    {
        Should.Throw<DomainException>(() => Make(StockKind.Receipt, "w2", Line(cost: 1m))).Message.ShouldContain("Only a transfer");
        Should.Throw<DomainException>(() => Make(StockKind.Receipt, null, Line(cost: 1m, to: "a1"))).Message.ShouldContain("only a transfer");
        Should.Throw<DomainException>(() => Make(StockKind.Transfer, "w2", Line())).Message.ShouldContain("location it goes to");
        Should.Throw<DomainException>(() => Make(StockKind.Transfer, null, Line(to: "main"))).Message.ShouldContain("already is at that location");

        var inside = Make(StockKind.Transfer, null, Line(to: "a1"));
        (inside.ToWarehouseCode, inside.Lines.Single().ToLocationCode).ShouldBe(("W1", "A1"));
    }

    [Fact]
    public void ADocumentNeedsLinesAndSaneDates()
    {
        Should.Throw<DomainException>(() => Make(StockKind.Receipt)).Message.ShouldContain("at least one line");
        Should.Throw<DomainException>(() => StockDocument.Create(StockKind.Receipt, "HQ", "w1", null, new DateOnly(1800, 1, 1), null, null, [Line(cost: 1m)], null))
            .Message.ShouldContain("date");
    }

    [Fact]
    public void AnAverageCostFollowsTheStockAndAnIssueOfEverythingTakesEverything()
    {
        var level = new StockLevel("HQ", "PEN", "W1");
        level.Add(3, 10m, 3.333333m);
        level.Add(0, 0m); // nothing moves, the version does

        level.AverageCost.ShouldBe(3.333333m);
        level.ValueOfIssue(1).ShouldBe(3.3333m);
        level.ValueOfIssue(3).ShouldBe(10m); // no rounding left behind
        level.Version.ShouldBe(2);
    }

    [Fact]
    public void WithNothingOnHandAnIssueCostsTheLastCost()
    {
        var level = new StockLevel("HQ", "PEN", "W1");
        level.Add(2, 20m, 10m);
        level.Add(-2, -20m);

        (level.Quantity, level.AverageCost, level.ValueOfIssue(1)).ShouldBe((0m, 10m, 10m));
    }

    [Fact]
    public void APostedDocumentIsNeitherChangedNorRemovedAndReversesOnce()
    {
        var document = Make(StockKind.Receipt, null, Line(cost: 4m));
        document.Post("RCV-2027-000001", "mona", DateTimeOffset.UtcNow, new Dictionary<int, decimal> { [1] = 4m });

        Should.Throw<DomainException>(() => document.Update("w1", null, Day, null, null, [Line(cost: 1m)])).Message.ShouldContain("cannot be changed");
        Should.Throw<DomainException>(document.RequireDraftToDelete);
        document.Lines.Single().PostedValue.ShouldBe(4m);

        document.MarkReversed("REV-2027-000001");
        Should.Throw<DomainException>(() => document.MarkReversed("REV-2027-000002")).Message.ShouldContain("already reversed");
    }

    [Fact]
    public void AReversalIsBornPostedAndStaysWhereItIs()
    {
        var original = Make(StockKind.Receipt, null, Line(cost: 4m));
        original.Post("RCV-2027-000001", "mona", DateTimeOffset.UtcNow, new Dictionary<int, decimal> { [1] = 4m });
        var reversal = StockDocument.CreateReversal(original, "REV-2027-000001", Day, "sara", DateTimeOffset.UtcNow);

        (reversal.Status, reversal.IsReversal, reversal.ReversesNumber).ShouldBe((StockStatus.Posted, true, "RCV-2027-000001"));
        Should.Throw<DomainException>(() => reversal.MarkReversed("REV-2027-000002")).Message.ShouldContain("stays");
    }

    [Theory]
    [InlineData("receipt", "RCV")]
    [InlineData("issue", "ISS")]
    [InlineData("adjustment", "ADJ")]
    [InlineData("transfer", "TRF")]
    [InlineData("reversal", "REV")]
    public void EveryKindHasItsOwnNumberPrefix(string type, string prefix)
    {
        StockDocumentTypes.Prefix(type).ShouldBe(prefix);
        StockCounter.Format(prefix, 2027, 12).ShouldBe($"{prefix}-2027-000012");
    }
}
