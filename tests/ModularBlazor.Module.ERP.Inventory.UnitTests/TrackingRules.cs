using ModularBlazor.Module.ERP.Inventory.Core;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

/// <summary>Batch codes, expiry dates and serial numbers on a stock line.</summary>
public sealed class TrackingRules
{
    private static readonly DateOnly Day = new(2027, 3, 15);

    private static StockDocument Document(StockKind kind, StockLineInput line) =>
        StockDocument.Create(kind, "HQ", "W1", null, Day, null, null, [line], "mona");

    [Theory]
    [InlineData(" b-17/a ", "B-17/A")]
    [InlineData("sn_001.2", "SN_001.2")]
    public void ALotIsUpperCaseAndKeepsItsPunctuation(string typed, string expected) => Rules.Lot(typed).ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("*")]
    [InlineData("دفعة")]
    public void ALotThatCouldBeMistakenForNoneOrIsNotEnglishIsRefused(string typed) => Should.Throw<DomainException>(() => Rules.Lot(typed));

    [Fact]
    public void SerialNumbersCanBePastedWithAnySeparatorInTheOrderTyped() =>
        Rules.SerialNumbers("a1, a2;a3\r\na4\ta5،a6").ShouldBe(["A1", "A2", "A3", "A4", "A5", "A6"]);

    [Fact]
    public void ASerialNumberListedTwiceOrTooManyAreRefused()
    {
        Should.Throw<DomainException>(() => Rules.SerialNumbers("a1 A1")).Message.ShouldContain("listed twice");
        Should.Throw<DomainException>(() => Rules.SerialNumbers(string.Join(' ', Enumerable.Range(1, 501).Select(i => $"S{i}")))).Message.ShouldContain("at most 500");
    }

    [Fact]
    public void ALineKeepsItsBatchExpiryAndSerialNumbersNormalised()
    {
        var batch = Document(StockKind.Receipt, new("MLK", "MAIN", null, 4, 2m, " b1 ", new DateOnly(2027, 6, 1))).Lines.Single();
        (batch.BatchCode, batch.ExpiryDate).ShouldBe(("B1", (DateOnly?)new DateOnly(2027, 6, 1)));
        batch.SerialList.ShouldBeEmpty();

        var serial = Document(StockKind.Receipt, new("SN1", "MAIN", null, 2, 9m, null, null, "a1\nb2")).Lines.Single();
        serial.BatchCode.ShouldBeNull();
        serial.SerialList.ShouldBe(["A1", "B2"]);
    }

    [Fact]
    public void SerialNumbersAreOneEachAndWholeUnits()
    {
        Should.Throw<DomainException>(() => Document(StockKind.Receipt, new("SN1", "MAIN", null, 3, 9m, null, null, "a1 a2"))).Message.ShouldContain("2 serial numbers for a quantity of 3");
        Should.Throw<DomainException>(() => Document(StockKind.Receipt, new("SN1", "MAIN", null, 1.5m, 9m, null, null, "a1"))).Message.ShouldContain("whole units");
    }

    [Fact]
    public void ABatchAndSerialNumbersAreNotBothGivenAndAnExpiryNeedsAnIncomingBatch()
    {
        Should.Throw<DomainException>(() => Document(StockKind.Receipt, new("X", "MAIN", null, 1, 1m, "b1", null, "s1"))).Message.ShouldContain("not both");
        Should.Throw<DomainException>(() => Document(StockKind.Receipt, new("X", "MAIN", null, 1, 1m, null, new DateOnly(2027, 6, 1)))).Message.ShouldContain("expiry date goes with the batch");
        Should.Throw<DomainException>(() => Document(StockKind.Issue, new("X", "MAIN", null, 1, null, "b1", new DateOnly(2027, 6, 1)))).Message.ShouldContain("expiry date goes with the batch");
    }

    [Fact]
    public void AnIssueMayLeaveTheBatchAndSerialNumbersOut()
    {
        var line = Document(StockKind.Issue, new("MLK", "MAIN", null, 2, null)).Lines.Single();

        (line.BatchCode, line.ExpiryDate, line.Serials).ShouldBe((null, null, null));
    }

    [Fact]
    public void AReversalKeepsWhatTheOriginalLinesNamed()
    {
        var original = Document(StockKind.Receipt, new("SN1", "MAIN", null, 2, 9m, null, null, "a1 b2"));
        original.Post("RCV-2027-000001", "mona", DateTimeOffset.UnixEpoch, new Dictionary<int, decimal> { [1] = 18m });

        var reversal = StockDocument.CreateReversal(original, "REV-2027-000001", Day, "mona", DateTimeOffset.UnixEpoch);

        reversal.Lines.Single().SerialList.ShouldBe(["A1", "B2"]);
    }
}
