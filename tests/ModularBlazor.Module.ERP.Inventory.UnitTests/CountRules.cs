using ModularBlazor.Module.ERP.Inventory.Core;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

/// <summary>A count sheet: the snapshot, what counters type, closing and approving.</summary>
public sealed class CountRules
{
    private static StockCount Sheet(params StockCount.Held[] held) =>
        StockCount.Start("HQ", "CNT-2027-000001", "w1", null, " yearly ", "mona", DateTimeOffset.UnixEpoch, held);

    private static StockCount.Held Pen(decimal quantity, string location = "MAIN") => new("PEN", location, "", null, quantity);

    [Fact]
    public void AStartedSheetListsWhatIsHeldInOrderAndIsCounting()
    {
        var sheet = Sheet(Pen(4, "B1"), new("INK", "MAIN", "", null, 2), Pen(10));

        (sheet.Status, sheet.WarehouseCode, sheet.Notes).ShouldBe((CountStatus.Counting, "W1", "yearly"));
        sheet.Lines.Select(l => (l.LineNumber, l.ItemCode, l.LocationCode, l.Expected)).ShouldBe([(1, "INK", "MAIN", 2m), (2, "PEN", "B1", 4m), (3, "PEN", "MAIN", 10m)]);
        sheet.Lines.ShouldAllBe(l => l.Counted == null && l.FromSnapshot);
    }

    [Fact]
    public void ASheetOfMoreThanTheLimitIsRefused() =>
        Should.Throw<DomainException>(() => Sheet([.. Enumerable.Range(1, StockCount.MaxLines + 1).Select(i => new StockCount.Held($"I{i}", "MAIN", "", null, 1))]))
            .Message.ShouldContain("one location at a time");

    [Fact]
    public void CountsAreKeptOnTheLineTheyNameAndAnUnnamedLineStaysUncounted()
    {
        var sheet = Sheet(Pen(10), new("INK", "MAIN", "", null, 2));

        sheet.SaveCounts([new("pen", "main", null, null, 9)]);

        sheet.Lines.Select(l => (l.ItemCode, l.Counted)).ShouldBe([("INK", (decimal?)null), ("PEN", (decimal?)9m)]);
        Should.Throw<DomainException>(() => sheet.Close()).Message.ShouldContain("1 lines are not counted yet");
    }

    [Fact]
    public void ARowTheSnapshotDoesNotHaveBecomesALineFoundWhereNothingWasHeldAndGoesWhenLeftOut()
    {
        var sheet = Sheet(Pen(10));

        sheet.SaveCounts([new("PEN", "MAIN", null, null, 10), new("MLK", "MAIN", "b9", new DateOnly(2027, 6, 1), 3)]);
        var found = sheet.Lines.Single(l => !l.FromSnapshot);
        (found.ItemCode, found.Lot, found.ExpiryDate, found.Expected, found.Counted, found.Difference).ShouldBe(("MLK", "B9", (DateOnly?)new DateOnly(2027, 6, 1), 0m, (decimal?)3m, 3m));

        sheet.SaveCounts([new("PEN", "MAIN", null, null, 10)]);
        sheet.Lines.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(-1, "not negative")]
    [InlineData(1.00001, "at most 4 decimals")]
    public void ABadQuantityIsRefused(double counted, string message) =>
        Should.Throw<DomainException>(() => Sheet(Pen(1)).SaveCounts([new("PEN", "MAIN", null, null, (decimal)counted)])).Message.ShouldContain(message);

    [Fact]
    public void ALineTypedTwiceAndAnExpiryWithoutABatchAreRefused()
    {
        var sheet = Sheet(Pen(1));

        Should.Throw<DomainException>(() => sheet.SaveCounts([new("PEN", "MAIN", null, null, 1), new("pen", "main", null, null, 2)])).Message.ShouldContain("twice");
        Should.Throw<DomainException>(() => sheet.SaveCounts([new("PEN", "MAIN", null, new DateOnly(2027, 1, 1), 1)])).Message.ShouldContain("expiry date goes with a batch");
    }

    [Fact]
    public void AClosedSheetShowsItsDifferencesCanBeReopenedAndOnlyThenCounted()
    {
        var sheet = Sheet(Pen(10), new("INK", "MAIN", "", null, 2));
        sheet.SaveCounts([new("PEN", "MAIN", null, null, 9), new("INK", "MAIN", null, null, 2)]);

        sheet.Close();

        sheet.Status.ShouldBe(CountStatus.Review);
        sheet.Differences.Select(l => (l.ItemCode, l.Difference)).ShouldBe([("PEN", -1m)]);
        Should.Throw<DomainException>(() => sheet.SaveCounts([])).Message.ShouldContain("cannot be counted");
        sheet.Reopen();
        sheet.Status.ShouldBe(CountStatus.Counting);
    }

    [Fact]
    public void AnApprovedOrCancelledSheetStaysAndOnlyAClosedOneIsApproved()
    {
        var sheet = Sheet(Pen(10));
        Should.Throw<DomainException>(() => sheet.Approved("ADJ-1")).Message.ShouldContain("cannot be approved");

        sheet.SaveCounts([new("PEN", "MAIN", null, null, 10)]);
        sheet.Close();
        sheet.AdjustmentMade(5);
        sheet.Approved("ADJ-2027-000001");

        (sheet.Status, sheet.AdjustmentId, sheet.AdjustmentNumber).ShouldBe((CountStatus.Approved, (int?)5, "ADJ-2027-000001"));
        Should.Throw<DomainException>(() => sheet.Cancel()).Message.ShouldContain("approved");
    }

    [Fact]
    public void ACountHasItsOwnNumberPrefix() => StockDocumentTypes.Prefix(StockDocumentTypes.Count).ShouldBe("CNT");
}
