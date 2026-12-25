using ModularBlazor.Module.ERP.Inventory.Core;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

/// <summary>What a posted document asks of Finance, and how a document follows the answers.</summary>
public sealed class LedgerRules
{
    private static string Role(string warehouse) => warehouse == "W2" ? "stock-branch" : "stock";

    [Theory]
    [InlineData(StockKind.Receipt, "stock-receipt", "goods-received")]
    [InlineData(StockKind.Issue, "stock-issue", "stock-issue")]
    [InlineData(StockKind.Adjustment, "stock-adjustment", "stock-adjustment")]
    public void EveryKindHasATypeAndACounterRole(StockKind kind, string type, string counter)
    {
        LedgerRequests.TypeOf(kind).ShouldBe(type);
        LedgerRequests.CounterRole(kind).ShouldBe(counter);
    }

    [Fact]
    public void AnIssueAgainstASalesOrderIsGoodsDeliveredWithCostOfGoodsSold()
    {
        LedgerRequests.CounterRole(StockKind.Issue, againstOrder: true).ShouldBe("cost-of-goods-sold");
        LedgerRequests.CounterRole(StockKind.Receipt, againstOrder: true).ShouldBe("goods-received");

        var lines = LedgerRequests.Lines(StockKind.Issue, [("W1", -16m)], Role, againstOrder: true);

        lines.Select(l => (l.Role, l.Amount)).ShouldBe([("cost-of-goods-sold", 16m), ("stock", -16m)], ignoreOrder: true);
        lines.Sum(l => l.Amount).ShouldBe(0m);
    }

    [Fact]
    public void AReceiptAgainstASalesOrderIsGoodsReturnedWhichTakesCostOfGoodsSoldBack()
    {
        LedgerRequests.CounterRole(StockKind.Receipt, againstOrder: true, customerReturn: true).ShouldBe("cost-of-goods-sold");

        var lines = LedgerRequests.Lines(StockKind.Receipt, [("W1", 8m)], Role, againstOrder: true, customerReturn: true);

        lines.Select(l => (l.Role, l.Amount)).ShouldBe([("cost-of-goods-sold", -8m), ("stock", 8m)], ignoreOrder: true);
        lines.Sum(l => l.Amount).ShouldBe(0m);
    }

    [Fact]
    public void AReceiptAgainstAPurchaseOrderIsStillGoodsReceived() =>
        LedgerRequests.CounterRole(StockKind.Receipt, againstOrder: true).ShouldBe("goods-received");

    [Fact]
    public void AReceiptBooksTheStockAndTheOtherSideOfTheSameAmount()
    {
        var lines = LedgerRequests.Lines(StockKind.Receipt, [("W1", 30m), ("W1", 20m)], Role);

        lines.Select(l => (l.Role, l.Amount)).ShouldBe([("goods-received", -50m), ("stock", 50m)], ignoreOrder: true);
        lines.Sum(l => l.Amount).ShouldBe(0m);
    }

    [Fact]
    public void ATransferWithinOneRoleBooksNothing() =>
        LedgerRequests.Lines(StockKind.Transfer, [("W1", -20m), ("W1", 20m)], Role).ShouldBeEmpty();

    [Fact]
    public void ATransferBetweenTwoRolesMovesTheValue() =>
        LedgerRequests.Lines(StockKind.Transfer, [("W1", -20m), ("W2", 20m)], Role).Select(l => (l.Role, l.Amount))
            .ShouldBe([("stock", -20m), ("stock-branch", 20m)], ignoreOrder: true);

    [Fact]
    public void ADocumentWithNoValueBooksNothing() =>
        LedgerRequests.Lines(StockKind.Receipt, [("W1", 0m)], Role).ShouldBeEmpty();

    [Theory]
    [InlineData(null, "stock")]
    [InlineData("  ", "stock")]
    [InlineData("Stock-Branch", "stock-branch")]
    public void ALedgerRoleIsLowerCaseAndDefaultsToStock(string? given, string expected) => Rules.LedgerRole(given).ShouldBe(expected);

    [Theory]
    [InlineData("stock branch")]
    [InlineData("مخزن")]
    [InlineData("a-very-long-role-that-goes-on-and-on-and-on-and-on-and-on-and-on")]
    public void ABadLedgerRoleIsRefused(string role) => Should.Throw<DomainException>(() => Rules.LedgerRole(role));

    [Fact]
    public void AWarehouseKeepsItsRoleWhenAnUpdateLeavesItOut()
    {
        var warehouse = Warehouse.Create("HQ", "W2", "Branch", null);
        warehouse.Update("Branch", null, true, "stock-branch");
        warehouse.Update("Branch 2", null, true);

        warehouse.LedgerRole.ShouldBe("stock-branch");
    }

    private static StockDocument Posted()
    {
        var document = StockDocument.Create(StockKind.Receipt, "HQ", "W1", null, new DateOnly(2027, 3, 15), null, null, [new("PEN", "MAIN", null, 1, 5m)], "mona");
        document.Post("RCV-2027-000001", "mona", DateTimeOffset.UnixEpoch, new Dictionary<int, decimal> { [1] = 5m });
        return document;
    }

    [Fact]
    public void ASendCountsAttemptsAndAnAnswerToAnOlderOneIsIgnored()
    {
        var document = Posted();
        document.SendToLedger();
        document.LedgerRefused(1, "missing-rule", "No rule.").ShouldBeTrue();
        document.SendToLedger();

        document.LedgerRefused(1, "missing-rule", "No rule.").ShouldBeFalse();
        document.LedgerBooked(1, "JV-1").ShouldBeFalse();
        document.LedgerStatus.ShouldBe(LedgerStatus.Pending);
        document.LedgerBooked(2, "JV-2").ShouldBeTrue();
        (document.LedgerStatus, document.LedgerEntry, document.LedgerReason).ShouldBe((LedgerStatus.Posted, "JV-2", null));
    }

    [Fact]
    public void ABookedDocumentIsNotRefusedAfterwardsAndAnAnswerDoesNotChangeItsVersion()
    {
        var document = Posted();
        var version = document.Version;
        document.SendToLedger();
        document.LedgerBooked(1, "JV-1");

        document.LedgerRefused(1, "x", "x").ShouldBeFalse();
        document.LedgerStatus.ShouldBe(LedgerStatus.Posted);
        document.Version.ShouldBe(version);
    }

    [Fact]
    public void ADraftIsNotSentToFinance() =>
        Should.Throw<DomainException>(() => StockDocument.Create(StockKind.Receipt, "HQ", "W1", null, new DateOnly(2027, 3, 15), null, null,
            [new("PEN", "MAIN", null, 1, 5m)], "mona").SendToLedger());

    [Fact]
    public void ProductionDocumentsBookAgainstWorkInProgressWhichBothDirectionsShare()
    {
        LedgerRequests.CounterRole(StockKind.Issue, production: true).ShouldBe("work-in-progress");
        LedgerRequests.CounterRole(StockKind.Receipt, production: true).ShouldBe("work-in-progress");

        LedgerRequests.Lines(StockKind.Issue, [("W1", -30m)], Role, production: true).Select(l => (l.Role, l.Amount)).ShouldBe([("stock", -30m), ("work-in-progress", 30m)]);
        LedgerRequests.Lines(StockKind.Receipt, [("W1", 90m)], Role, production: true).Select(l => (l.Role, l.Amount)).ShouldBe([("stock", 90m), ("work-in-progress", -90m)]);
    }
}
