using Ardalis.Result;
using Mediator;
using NSubstitute;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.Infrastructure.Data;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;
using soft.square.net.WebApi.Data;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

// Stock counts: the sheet, counting blind, closing, and approving into one adjustment.
public sealed partial class StockTests
{
    private sealed class Counts(InventoryDbContext context, string user = "mona")
    {
        private readonly Stock _stock = new(context, user);

        public StartStockCountHandler Start => new(new EfRepository<StockCount>(context), new EfRepository<StockBalance>(context), new EfRepository<Warehouse>(context),
            _stock.Companies, new StockNumbers(context), new Transactions(context), new Caller(user), TimeProvider.System);

        public SaveStockCountHandler Save => new(new EfRepository<StockCount>(context), new EfRepository<ItemCopy>(context), new EfRepository<Warehouse>(context));

        public CloseStockCountHandler Close => new(new EfRepository<StockCount>(context));
        public ReopenStockCountHandler Reopen => new(new EfRepository<StockCount>(context));
        public CancelStockCountHandler Cancel => new(new EfRepository<StockCount>(context));
        public GetStockCountHandler Get => new(new EfRepository<StockCount>(context));

        public ApproveStockCountHandler Approve
        {
            get
            {
                var post = _stock.Post;
                var sender = Substitute.For<ISender>();
                sender.Send(Arg.Any<PostStockDocumentCommand>(), Arg.Any<CancellationToken>())
                    .Returns(call => new ValueTask<Result<StockDocumentDto>>(post.Handle(call.Arg<PostStockDocumentCommand>(), Ct).AsTask()));
                return new(new EfRepository<StockCount>(context), new EfRepository<StockDocument>(context), new EfRepository<ItemCopy>(context), _stock.Poster, sender,
                    new Caller(user), TimeProvider.System);
            }
        }
    }

    private static CountInput Found(string item, string location, decimal counted, string? lot = null, DateOnly? expiry = null) => new(item, location, lot, expiry, counted);

    private async Task<StockCountDto> StartCountAsync(string tenant, string warehouse = "W1", string? location = null)
    {
        await using var context = database.For(tenant);
        var started = await new Counts(context).Start.Handle(new StartStockCountCommand("HQ", warehouse, location, "yearly"), Ct);
        started.IsSuccess.ShouldBeTrue(string.Join("; ", started.Errors));
        return started.Value;
    }

    private async Task<Result<StockCountDto>> SaveCountAsync(string tenant, StockCountDto count, params CountInput[] rows)
    {
        await using var context = database.For(tenant);
        return await new Counts(context).Save.Handle(new SaveStockCountCommand("HQ", count.Id, count.Version, rows), Ct);
    }

    /// <summary>Counts every line of the snapshot as many as the system expects (read from the database, as the counters cannot see it), except the changes given.</summary>
    private async Task<CountInput[]> SameAsAsync(string tenant, StockCountDto count, params CountInput[] changes)
    {
        await using var context = database.For(tenant);
        var sheet = (await new EfRepository<StockCount>(context).FirstOrDefaultAsync(new StockCountSpec("HQ", count.Id), Ct))!;
        bool Is(CountInput c, StockCountLine l) => c.Item == l.ItemCode && c.Location == l.LocationCode && (c.Lot ?? "") == l.Lot;
        return
        [
            .. sheet.Lines.OrderBy(l => l.LineNumber).Select(l => changes.FirstOrDefault(c => Is(c, l)) ?? new CountInput(l.ItemCode, l.LocationCode, l.Lot.Length == 0 ? null : l.Lot, l.ExpiryDate, l.Counted ?? l.Expected)),
            .. changes.Where(c => !sheet.Lines.Any(l => Is(c, l)))
        ];
    }

    private async Task<StockCountDto> ReadCountAsync(string tenant, int id)
    {
        await using var context = database.For(tenant);
        return (await new Counts(context).Get.Handle(new GetStockCountQuery("HQ", id), Ct)).Value;
    }

    private async Task<Result<StockCountDto>> StepAsync(string tenant, StockCountDto count, string step)
    {
        await using var context = database.For(tenant);
        var counts = new Counts(context);
        return step switch
        {
            "close" => await counts.Close.Handle(new CloseStockCountCommand("HQ", count.Id, count.Version), Ct),
            "reopen" => await counts.Reopen.Handle(new ReopenStockCountCommand("HQ", count.Id, count.Version), Ct),
            "cancel" => await counts.Cancel.Handle(new CancelStockCountCommand("HQ", count.Id, count.Version), Ct),
            _ => await counts.Approve.Handle(new ApproveStockCountCommand("HQ", count.Id, count.Version), Ct)
        };
    }

    private async Task StockForCountAsync(string tenant)
    {
        await SeedAsync(tenant);
        await MakeAsync(tenant, StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m), Line("PEN", "A1", 4, 5m), Line("INK", "MAIN", 6, 2m));
        await MakeAsync(tenant, StockKind.Receipt, "W1", null, Lot("MLK", "MAIN", 8, 2m, "B1", Later), Lot("SN1", "MAIN", 3, 100m, serials: "S1 S2 S3"));
    }

    [Fact]
    public async Task AStartedCountCopiesWhatIsHeldAndTakesTheNextNumber()
    {
        await StockForCountAsync("c-start");

        var all = await StartCountAsync("c-start");
        var location = await StartCountAsync("c-start", "W1", "A1");

        all.Number.ShouldBe($"CNT-{DateTime.UtcNow.Year}-000001");
        location.Number.ShouldBe($"CNT-{DateTime.UtcNow.Year}-000002");
        all.Status.ShouldBe(CountStatus.Counting);
        all.Lines.Select(l => (l.ItemCode, l.LocationCode, l.Lot)).ShouldBe(
            [("INK", "MAIN", null), ("MLK", "MAIN", "B1"), ("PEN", "A1", null), ("PEN", "MAIN", null), ("SN1", "MAIN", "S1"), ("SN1", "MAIN", "S2"), ("SN1", "MAIN", "S3")]);
        location.Lines.Select(l => (l.ItemCode, l.LocationCode)).ShouldBe([("PEN", "A1")]);
    }

    [Fact]
    public async Task TheExpectedQuantitiesAreHiddenWhileCountingAndShownOnceClosed()
    {
        await StockForCountAsync("c-blind");
        var count = await StartCountAsync("c-blind", "W1", "A1");

        count.Lines.ShouldAllBe(l => l.Expected == null && l.Counted == null && l.Difference == null);
        var counted = (await SaveCountAsync("c-blind", count, Found("PEN", "A1", 3))).Value;
        counted.Lines.Single().Expected.ShouldBeNull();

        var closed = (await StepAsync("c-blind", counted, "close")).Value;
        var line = closed.Lines.Single();
        (closed.Status, line.Expected, line.Counted, line.Difference).ShouldBe((CountStatus.Review, (decimal?)4m, (decimal?)3m, (decimal?)-1m));
    }

    [Fact]
    public async Task ACountClosesOnlyWhenEveryLineIsCountedAndAnUnknownItemOrPlaceIsRefused()
    {
        await StockForCountAsync("c-close");
        var count = await StartCountAsync("c-close", "W1", "MAIN");

        await using (var context = database.For("c-close"))
            (await Should.ThrowAsync<DomainException>(() => new Counts(context).Close.Handle(new CloseStockCountCommand("HQ", count.Id, count.Version), Ct).AsTask()))
                .Message.ShouldContain("lines are not counted yet");

        (await SaveCountAsync("c-close", count, Found("NOPE", "MAIN", 1))).Errors.Single().ShouldContain("there is no such item");
        (await SaveCountAsync("c-close", count, Found("PEN", "ZZ", 1))).Errors.Single().ShouldContain("no such location");
        (await SaveCountAsync("c-close", count, Found("PEN", "A1", 1))).Errors.Single().ShouldContain("location MAIN");
        (await SaveCountAsync("c-close", count, Found("PEN", "MAIN", 1, "B9"))).Errors.Single().ShouldContain("not tracked");
        (await SaveCountAsync("c-close", count, Found("MLK", "MAIN", 1))).Errors.Single().ShouldContain("give the batch");
        (await SaveCountAsync("c-close", count, Found("SN1", "MAIN", 2, "S1"))).Errors.Single().ShouldContain("1 (found) or 0");
        (await Should.ThrowAsync<DomainException>(() => SaveCountAsync("c-close", count, Found("SN1", "MAIN", 1, "NEW9"), Found("SN1", "MAIN", 1, "NEW9"))))
            .Message.ShouldContain("on the sheet twice");
    }

    [Fact]
    public async Task ApprovingPostsOneAdjustmentAndTheStockIsAsCounted()
    {
        await StockForCountAsync("c-adj");
        var count = await StartCountAsync("c-adj", "W1", "MAIN");
        var counted = (await SaveCountAsync("c-adj", count, await SameAsAsync("c-adj", count,
            Found("INK", "MAIN", 4), Found("PEN", "MAIN", 13), Found("MLK", "MAIN", 6, "B1"), Found("SN1", "MAIN", 0, "S3"), Found("SN1", "MAIN", 1, "S9"),
            Found("MLK", "MAIN", 2, "B2", Soon)))).Value;
        var closed = (await StepAsync("c-adj", counted, "close")).Value;

        var approved = await StepAsync("c-adj", closed, "approve");

        approved.IsSuccess.ShouldBeTrue(string.Join("; ", approved.Errors));
        approved.Value.Status.ShouldBe(CountStatus.Approved);
        approved.Value.AdjustmentNumber.ShouldStartWith("ADJ-");
        (await LevelAsync("c-adj", "INK")).Quantity.ShouldBe(4m);           // shortage of 2 taken out at the average cost
        (await LevelAsync("c-adj", "PEN")).Quantity.ShouldBe(17m);          // 14 + 3 found; the A1 location was not counted
        (await RowsAsync("c-adj", "MLK")).Select(b => (b.Lot, b.ExpiryDate, b.Quantity)).ShouldBe([("B2", (DateOnly?)Soon, 2m), ("B1", (DateOnly?)Later, 6m)], ignoreOrder: true);
        (await RowsAsync("c-adj", "SN1")).Select(b => b.Lot).ShouldBe(["S1", "S2", "S9"], ignoreOrder: true);

        await using var context = database.For("c-adj");
        var adjustments = await new EfRepository<StockDocument>(context).ListAsync(new StockDocumentPageSpec("HQ", StockKind.Adjustment, null, null, 0, 10), Ct);
        var adjustment = adjustments.Single();
        (adjustment.Number, adjustment.Reference, adjustment.Status).ShouldBe((approved.Value.AdjustmentNumber, count.Number, StockStatus.Posted));
        (await ReadCountAsync("c-adj", count.Id)).Status.ShouldBe(CountStatus.Approved);
    }

    [Fact]
    public async Task StockThatMovedWhileCountingIsNotUndone()
    {
        await StockForCountAsync("c-move");
        var count = await StartCountAsync("c-move", "W1", "MAIN");
        await MakeAsync("c-move", StockKind.Receipt, "W1", null, Line("INK", "MAIN", 5, 2m)); // arrives after the snapshot
        var counted = (await SaveCountAsync("c-move", count, await SameAsAsync("c-move", count, Found("INK", "MAIN", 6)))).Value;
        var closed = (await StepAsync("c-move", counted, "close")).Value;

        var approved = await StepAsync("c-move", closed, "approve");

        approved.Value.Status.ShouldBe(CountStatus.Approved);
        approved.Value.AdjustmentNumber.ShouldBeNull(); // counted as expected: nothing to post
        (await LevelAsync("c-move", "INK")).Quantity.ShouldBe(11m);
    }

    [Fact]
    public async Task ARefusedPostingKeepsTheDraftAndApprovingAgainPostsItAndNoSecondOneIsMade()
    {
        await StockForCountAsync("c-retry");
        var count = await StartCountAsync("c-retry", "W1", "MAIN");
        var counted = (await SaveCountAsync("c-retry", count, await SameAsAsync("c-retry", count, Found("INK", "MAIN", 2)))).Value;
        var closed = (await StepAsync("c-retry", counted, "close")).Value;
        await MakeAsync("c-retry", StockKind.Issue, "W1", null, Line("INK", "MAIN", 6)); // everything is gone, so the shortage of 4 cannot come out

        var refused = await StepAsync("c-retry", closed, "approve");

        refused.IsSuccess.ShouldBeFalse();
        refused.Errors.Single().ShouldContain("not enough");
        var waiting = await ReadCountAsync("c-retry", count.Id);
        (waiting.Status, waiting.AdjustmentId.HasValue).ShouldBe((CountStatus.Review, true));

        await MakeAsync("c-retry", StockKind.Receipt, "W1", null, Line("INK", "MAIN", 10, 2m));
        var again = await StepAsync("c-retry", waiting, "approve");

        again.IsSuccess.ShouldBeTrue(string.Join("; ", again.Errors));
        again.Value.AdjustmentId.ShouldBe(waiting.AdjustmentId);
        await using var context = database.For("c-retry");
        (await new EfRepository<StockDocument>(context).ListAsync(new StockDocumentPageSpec("HQ", StockKind.Adjustment, null, null, 0, 10), Ct)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ACountCanBeReopenedAndCancelledButNotApprovedWhileCounting()
    {
        await StockForCountAsync("c-state");
        var count = await StartCountAsync("c-state", "W1", "A1");

        (await StepAsync("c-state", count, "approve")).Errors.Single().ShouldContain("only a closed count is approved");

        var counted = (await SaveCountAsync("c-state", count, Found("PEN", "A1", 4))).Value;
        var closed = (await StepAsync("c-state", counted, "close")).Value;
        var reopened = (await StepAsync("c-state", closed, "reopen")).Value;
        reopened.Status.ShouldBe(CountStatus.Counting);
        var cancelled = (await StepAsync("c-state", reopened, "cancel")).Value;
        cancelled.Status.ShouldBe(CountStatus.Cancelled);

        (await SaveCountAsync("c-state", cancelled, Found("PEN", "A1", 4))).Errors.Single().ShouldContain("cannot be counted");
        (await LevelAsync("c-state", "PEN")).Quantity.ShouldBe(14m);
    }
}
