using soft.square.net.WebApi.SharedKernel;
using Ardalis.Result;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.Infrastructure.Data;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

/// <summary>Stock documents as the handlers run them, on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed partial class StockTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);

    private async Task SeedAsync(string tenant, bool allowNegative = false)
    {
        await using var context = database.For(tenant);
        context.Add(CompanyCopy.Create("HQ", "HQ", "HQ", "EGP", true, 1));
        context.Add(ItemCopy.Create("PEN", "Pen", "قلم", "PCS", true, Tracking.None, null, true, 1));
        context.Add(ItemCopy.Create("INK", "Ink", "حبر", "PCS", true, Tracking.None, null, true, 1));
        context.Add(ItemCopy.Create("SN1", "Laptop", "حاسوب", "PCS", true, Tracking.Serial, null, true, 1));
        context.Add(ItemCopy.Create("MLK", "Milk", "حليب", "PCS", true, Tracking.Batch, null, true, 1));
        context.Add(ItemCopy.Create("SVC", "Service", "خدمة", "HOUR", false, Tracking.None, null, true, 1));
        var main = Warehouse.Create("HQ", "W1", "Main", null);
        main.AddLocation("A1", "Rack A1", null);
        context.Add(main);
        context.Add(Warehouse.Create("HQ", "W2", "Branch", null));
        if (allowNegative) context.Add(StockSettings.Create("HQ", true));
        await context.SaveChangesAsync(Ct);
    }

    private sealed class Stock(InventoryDbContext context, string user = "mona")
    {
        private readonly NoEvents _events = new();
        private readonly IStockStore _store = new StockStore(context);
        public List<(string Type, object Data)> Published => _events.Published;

        public StockPoster Poster => new(new EfRepository<ItemCopy>(context), new EfRepository<Warehouse>(context), new EfRepository<StockBalance>(context), _store,
            new EfRepository<OrderCopy>(context), new EfRepository<OrderTolerance>(context), new EfRepository<SalesOrderCopy>(context));

        public CreateStockDocumentHandler Create => new(new EfRepository<StockDocument>(context),
            new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies()), Poster,
            new EfRepository<OrderCopy>(context), new EfRepository<SalesOrderCopy>(context), new Caller(user));

        public UpdateStockDocumentHandler Update => new(new EfRepository<StockDocument>(context), Poster, new EfRepository<OrderCopy>(context), new EfRepository<SalesOrderCopy>(context));

        public DeleteStockDocumentHandler Delete => new(new EfRepository<StockDocument>(context));

        public CompanyDirectory Companies => new(new EfRepository<CompanyCopy>(context), new NoCompanies());

        public PostStockDocumentHandler Post => new(new EfRepository<StockDocument>(context), new EfRepository<StockSettings>(context),
            new EfRepository<Warehouse>(context), Companies, Poster, _store, new StockNumbers(context), new Transactions(context), _events, new Caller(user),
            TimeProvider.System, new EfRepository<OrderCopy>(context), new EfRepository<OrderTolerance>(context), new EfRepository<SalesOrderCopy>(context));

        public ReverseStockDocumentHandler Reverse => new(new EfRepository<StockDocument>(context), new EfRepository<StockMove>(context),
            new EfRepository<StockSettings>(context), new EfRepository<Warehouse>(context), Companies, Poster, _store, new StockNumbers(context),
            new Transactions(context), _events, new Caller(user), TimeProvider.System, new EfRepository<OrderCopy>(context), new EfRepository<SalesOrderCopy>(context));

        public RetryLedgerHandler Retry => new(new EfRepository<StockDocument>(context), new EfRepository<StockMove>(context),
            new EfRepository<Warehouse>(context), Companies, _events);

        public EntryPostedHandler Booked => new(new EfRepository<StockDocument>(context));

        public PostingRejectedHandler Refused => new(new EfRepository<StockDocument>(context));
    }

    private static StockLineInput Line(string item, string location, decimal quantity, decimal? cost = null, string? to = null) => new(item, location, to, quantity, cost);

    private async Task<Result<StockDocumentDto>> DraftAsync(string tenant, StockKind kind, string warehouse, string? to, params StockLineInput[] lines)
    {
        await using var context = database.For(tenant);
        return await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", kind, warehouse, to, Day, "ref", null, lines), Ct);
    }

    private async Task<Result<StockDocumentDto>> PostAsync(string tenant, StockDocumentDto draft)
    {
        await using var context = database.For(tenant);
        return await new Stock(context).Post.Handle(new PostStockDocumentCommand("HQ", draft.Id, draft.Version), Ct);
    }

    /// <summary>Writes a draft and posts it.</summary>
    private async Task<Result<StockDocumentDto>> MakeAsync(string tenant, StockKind kind, string warehouse, string? to, params StockLineInput[] lines)
    {
        var draft = await DraftAsync(tenant, kind, warehouse, to, lines);
        draft.IsSuccess.ShouldBeTrue(string.Join("; ", draft.Errors));
        return await PostAsync(tenant, draft.Value);
    }

    private async Task<StockLevel> LevelAsync(string tenant, string item, string warehouse = "W1")
    {
        await using var context = database.For(tenant);
        return (await new EfRepository<StockLevel>(context).ListAsync(new StockLevelsSpec("HQ", warehouse, item, false, 0, 10), Ct)).Single();
    }

    private async Task<Dictionary<string, decimal>> BalancesAsync(string tenant, string item, string warehouse = "W1")
    {
        await using var context = database.For(tenant);
        return (await new EfRepository<StockBalance>(context).ListAsync(new StockBalancesSpec("HQ", warehouse, item), Ct)).ToDictionary(b => b.LocationCode, b => b.Quantity);
    }

    [Fact]
    public async Task AReceiptPostsWithANumberMovesLevelAndBalance()
    {
        await SeedAsync("rcv");

        var posted = await MakeAsync("rcv", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));
        (posted.Value.Status, posted.Value.Number).ShouldBe((StockStatus.Posted, "RCV-2027-000001"));
        posted.Value.Lines.Single().Value.ShouldBe(50m);
        var level = await LevelAsync("rcv", "PEN");
        (level.Quantity, level.Value, level.AverageCost).ShouldBe((10m, 50m, 5m));
        (await BalancesAsync("rcv", "PEN"))["MAIN"].ShouldBe(10m);

        await using var context = database.For("rcv");
        var moves = await new EfRepository<StockMove>(context).ListAsync(new DocumentMovesSpec("HQ", posted.Value.Id), Ct);
        var move = moves.Single();
        (move.Quantity, move.Value, move.UnitCost, move.DocumentNumber).ShouldBe((10m, 50m, 5m, "RCV-2027-000001"));
    }

    [Fact]
    public async Task TheAverageCostMovesWithReceiptsAndIssuesTakeItsValue()
    {
        await SeedAsync("avg");
        await MakeAsync("avg", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));
        await MakeAsync("avg", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 7m));

        var level = await LevelAsync("avg", "PEN");
        (level.Quantity, level.Value, level.AverageCost).ShouldBe((20m, 120m, 6m));

        var issue = await MakeAsync("avg", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 5));
        issue.Value.Lines.Single().Value.ShouldBe(30m);
        level = await LevelAsync("avg", "PEN");
        (level.Quantity, level.Value, level.AverageCost).ShouldBe((15m, 90m, 6m));

        // Taking everything takes everything, so no rounding is left behind.
        await MakeAsync("avg", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 15));
        level = await LevelAsync("avg", "PEN");
        (level.Quantity, level.Value).ShouldBe((0m, 0m));
    }

    [Fact]
    public async Task AnIssueOfMoreThanTheLocationHoldsIsRefusedAndTakesNoNumber()
    {
        await SeedAsync("short");
        await MakeAsync("short", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 4, 5m));

        var refused = await MakeAsync("short", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 5));

        refused.Status.ShouldBe(ResultStatus.Conflict);
        refused.Errors.Single().ShouldContain("not enough");
        (await LevelAsync("short", "PEN")).Quantity.ShouldBe(4m);

        var next = await MakeAsync("short", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 4));
        next.Value.Number.ShouldBe("ISS-2027-000001"); // the refused posting gave its number back
    }

    [Fact]
    public async Task TheCompanySettingAllowsNegativeStock()
    {
        await SeedAsync("neg", allowNegative: true);
        await MakeAsync("neg", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 2, 10m));

        var posted = await MakeAsync("neg", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 5));

        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));
        var level = await LevelAsync("neg", "PEN");
        (level.Quantity, level.Value).ShouldBe((-3m, -30m));
        (await BalancesAsync("neg", "PEN"))["MAIN"].ShouldBe(-3m);
    }

    [Fact]
    public async Task ATransferCarriesItsValueBetweenLocationsAndWarehouses()
    {
        await SeedAsync("trf");
        await MakeAsync("trf", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        var within = await MakeAsync("trf", StockKind.Transfer, "W1", "W1", Line("PEN", "MAIN", 4, to: "A1"));
        within.IsSuccess.ShouldBeTrue(string.Join("; ", within.Errors));
        var places = await BalancesAsync("trf", "PEN");
        (places["MAIN"], places["A1"]).ShouldBe((6m, 4m));
        (await LevelAsync("trf", "PEN")).Value.ShouldBe(50m);

        var across = await MakeAsync("trf", StockKind.Transfer, "W1", "W2", Line("PEN", "A1", 4, to: "MAIN"));
        across.IsSuccess.ShouldBeTrue(string.Join("; ", across.Errors));
        var (source, target) = (await LevelAsync("trf", "PEN", "W1"), await LevelAsync("trf", "PEN", "W2"));
        (source.Quantity, source.Value).ShouldBe((6m, 30m));
        (target.Quantity, target.Value, target.AverageCost).ShouldBe((4m, 20m, 5m));
        across.Value.Number.ShouldBe("TRF-2027-000002");
    }

    [Fact]
    public async Task AnAdjustmentAddsOrTakesOutAndTheEventCarriesTheMoves()
    {
        await SeedAsync("adj");
        await MakeAsync("adj", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 4m));

        var draft = await DraftAsync("adj", StockKind.Adjustment, "W1", null, Line("PEN", "MAIN", 2), Line("INK", "MAIN", 3, 9m), Line("PEN", "MAIN", -1));
        draft.IsSuccess.ShouldBeTrue(string.Join("; ", draft.Errors));
        await using var context = database.For("adj");
        var stock = new Stock(context);
        var posted = await stock.Post.Handle(new PostStockDocumentCommand("HQ", draft.Value.Id, draft.Value.Version), Ct);

        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));
        posted.Value.Lines.Select(l => l.Value).ShouldBe([8m, 27m, 4m]); // added at the average cost, at the typed cost, taken at the average
        var level = await LevelAsync("adj", "PEN");
        (level.Quantity, level.Value).ShouldBe((11m, 44m));

        var posting = (StockPosted)stock.Published.Single(e => e.Type == InventoryEvents.StockPosted).Data;
        (posting.Number, posting.Kind, posting.Moves.Count).ShouldBe(("ADJ-2027-000001", "Adjustment", 3));
        posting.Moves.Sum(m => m.Value).ShouldBe(31m);
    }

    [Fact]
    public async Task ReversingUndoesTheMovesOnceAndOnlyWhileTheStockIsStillThere()
    {
        await SeedAsync("rev");
        var receipt = (await MakeAsync("rev", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m))).Value;

        await using (var context = database.For("rev"))
        {
            var reversed = await new Stock(context).Reverse.Handle(new ReverseStockDocumentCommand("HQ", receipt.Id, receipt.Version, Day), Ct);
            reversed.IsSuccess.ShouldBeTrue(string.Join("; ", reversed.Errors));
            (reversed.Value.Number, reversed.Value.ReversesNumber).ShouldBe(("REV-2027-000001", "RCV-2027-000001"));
        }
        var level = await LevelAsync("rev", "PEN");
        (level.Quantity, level.Value).ShouldBe((0m, 0m));

        await using (var context = database.For("rev"))
        {
            var again = await new Stock(context).Reverse.Handle(new ReverseStockDocumentCommand("HQ", receipt.Id, receipt.Version + 1, Day), Ct);
            again.Status.ShouldBe(ResultStatus.Conflict);
            again.Errors.Single().ShouldContain("already reversed");
        }

        // A receipt whose stock has been issued cannot be reversed.
        var second = (await MakeAsync("rev", StockKind.Receipt, "W1", null, Line("INK", "MAIN", 5, 2m))).Value;
        await MakeAsync("rev", StockKind.Issue, "W1", null, Line("INK", "MAIN", 3));
        await using var read = database.For("rev");
        var refused = await new Stock(read).Reverse.Handle(new ReverseStockDocumentCommand("HQ", second.Id, second.Version, Day), Ct);
        refused.Status.ShouldBe(ResultStatus.Conflict);
        refused.Errors.Single().ShouldContain("cannot take");
        (await LevelAsync("rev", "INK")).Quantity.ShouldBe(2m);
    }

    [Fact]
    public async Task ReversingATransferPutsTheStockBack()
    {
        await SeedAsync("revtrf");
        await MakeAsync("revtrf", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));
        var transfer = (await MakeAsync("revtrf", StockKind.Transfer, "W1", "W2", Line("PEN", "MAIN", 4, to: "MAIN"))).Value;

        await using (var context = database.For("revtrf"))
            (await new Stock(context).Reverse.Handle(new ReverseStockDocumentCommand("HQ", transfer.Id, transfer.Version, Day), Ct)).IsSuccess.ShouldBeTrue();

        var (source, target) = (await LevelAsync("revtrf", "PEN", "W1"), await LevelAsync("revtrf", "PEN", "W2"));
        (source.Quantity, source.Value, target.Quantity, target.Value).ShouldBe((10m, 50m, 0m, 0m));
    }

    [Fact]
    public async Task OnlyADraftChangesOrGoes()
    {
        await SeedAsync("draft");
        var draft = (await DraftAsync("draft", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 1, 1m))).Value;

        await using (var context = database.For("draft"))
        {
            var changed = await new Stock(context).Update.Handle(new UpdateStockDocumentCommand("HQ", draft.Id, draft.Version, "W1", null, Day, "new", null,
                [Line("PEN", "MAIN", 2, 3m), Line("INK", "A1", 1, 1m)]), Ct);
            changed.Value.Lines.Count.ShouldBe(2);
            (await new Stock(context).Delete.Handle(new DeleteStockDocumentCommand("HQ", draft.Id, changed.Value.Version), Ct)).IsSuccess.ShouldBeTrue();
        }

        var posted = (await MakeAsync("draft", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 1, 1m))).Value;
        await using var read = database.For("draft");
        (await new Stock(read).Delete.Handle(new DeleteStockDocumentCommand("HQ", posted.Id, posted.Version), Ct)).Status.ShouldBe(ResultStatus.Conflict);
        (await new Stock(read).Update.Handle(new UpdateStockDocumentCommand("HQ", posted.Id, posted.Version, "W1", null, Day, null, null, [Line("PEN", "MAIN", 1, 1m)]), Ct))
            .Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task AnItemOrPlaceThatCannotTakeTheDocumentIsRefused()
    {
        await SeedAsync("bad");

        (await DraftAsync("bad", StockKind.Receipt, "W1", null, Line("SN1", "MAIN", 1, 1m))).Errors.Single().ShouldContain("serial");
        (await DraftAsync("bad", StockKind.Receipt, "W1", null, Line("SVC", "MAIN", 1, 1m))).Errors.Single().ShouldContain("not a stocked item");
        (await DraftAsync("bad", StockKind.Receipt, "W1", null, Line("NOPE", "MAIN", 1, 1m))).Errors.Single().ShouldContain("no item NOPE");
        (await DraftAsync("bad", StockKind.Receipt, "W1", null, Line("PEN", "SHELF", 1, 1m))).Errors.Single().ShouldContain("no location SHELF");
        (await DraftAsync("bad", StockKind.Receipt, "W9", null, Line("PEN", "MAIN", 1, 1m))).Status.ShouldBe(ResultStatus.Conflict);
        (await DraftAsync("bad", StockKind.Transfer, "W1", "W2", Line("PEN", "MAIN", 1, to: "A1"))).Errors.Single().ShouldContain("no location A1");
    }

    [Fact]
    public async Task TwoIssuesRacingForTheLastStockLetOneThrough()
    {
        await SeedAsync("race");
        await MakeAsync("race", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 5, 5m));
        var one = (await DraftAsync("race", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 5))).Value;
        var two = (await DraftAsync("race", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 5))).Value;

        var results = await Task.WhenAll(PostAsync("race", one), PostAsync("race", two));

        results.Count(r => r.IsSuccess).ShouldBe(1);
        results.Single(r => !r.IsSuccess).Status.ShouldBe(ResultStatus.Conflict);
        var level = await LevelAsync("race", "PEN");
        (level.Quantity, level.Value).ShouldBe((0m, 0m));
    }

    [Fact]
    public async Task NumbersCountPerKindAndYearWithoutGaps()
    {
        await SeedAsync("nums");

        var first = await MakeAsync("nums", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 5, 1m));
        var second = await MakeAsync("nums", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 5, 1m));
        var issue = await MakeAsync("nums", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 1));

        (first.Value.Number, second.Value.Number, issue.Value.Number).ShouldBe(("RCV-2027-000001", "RCV-2027-000002", "ISS-2027-000001"));
    }

    [Fact]
    public async Task TheMovesAreReadNewestFirstAndTheLevelsPageWithItemNames()
    {
        await SeedAsync("read");
        await MakeAsync("read", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 5, 2m), Line("INK", "A1", 1, 8m));
        await MakeAsync("read", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 2));

        await using var context = database.For("read");
        var levels = await new ListStockHandler(new EfRepository<StockLevel>(context), new EfRepository<ItemCopy>(context))
            .Handle(new ListStockQuery("HQ", "W1", null, true, 0, 20), Ct);
        levels.Value.Total.ShouldBe(2);
        levels.Value.Items.Select(l => (l.ItemCode, l.ItemNameAr, l.Quantity, l.Value)).ShouldBe([("INK", "حبر", 1m, 8m), ("PEN", "قلم", 3m, 6m)]);

        var moves = await new ListStockMovesHandler(new EfRepository<StockMove>(context)).Handle(new ListStockMovesQuery("HQ", null, "PEN", 0, 20), Ct);
        moves.Value.Items.Select(m => m.Quantity).ShouldBe([-2m, 5m]);
    }

    // ---- batches, expiry dates and serial numbers ----

    private static readonly DateOnly Soon = new(2027, 4, 1);
    private static readonly DateOnly Later = new(2027, 6, 1);

    private static StockLineInput Lot(string item, string location, decimal quantity, decimal? cost = null, string? batch = null, DateOnly? expiry = null,
        string? serials = null, string? to = null) => new(item, location, to, quantity, cost, batch, expiry, serials);

    private async Task<List<StockBalance>> RowsAsync(string tenant, string item, string warehouse = "W1")
    {
        await using var context = database.For(tenant);
        return [.. (await new EfRepository<StockBalance>(context).ListAsync(new StockBalancesSpec("HQ", warehouse, item), Ct)).Where(b => b.Quantity != 0)];
    }

    /// <summary>A document that saves as a draft and is refused when it posts.</summary>
    private async Task<Result<StockDocumentDto>> PostRefusedAsync(string tenant, StockKind kind, string warehouse, string? to, params StockLineInput[] lines) =>
        await MakeAsync(tenant, kind, warehouse, to, lines);

    private async Task StockMilkAsync(string tenant)
    {
        await SeedAsync(tenant);
        (await MakeAsync(tenant, StockKind.Receipt, "W1", null, Lot("MLK", "MAIN", 10, 2m, "B-LATE", Later), Lot("MLK", "MAIN", 5, 4m, "B-SOON", Soon)))
            .IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ABatchReceiptKeepsEachBatchWithItsExpiryDateAndOneAverageCost()
    {
        await StockMilkAsync("b-rcv");

        var rows = await RowsAsync("b-rcv", "MLK");
        rows.Select(b => (b.Lot, b.ExpiryDate, b.Quantity)).ShouldBe([("B-SOON", (DateOnly?)Soon, 5m), ("B-LATE", (DateOnly?)Later, 10m)]);
        var level = await LevelAsync("b-rcv", "MLK");
        (level.Quantity, level.Value).ShouldBe((15m, 40m));

        await using var context = database.For("b-rcv");
        var moves = await new EfRepository<StockMove>(context).ListAsync(new StockMovesSpec("HQ", null, "MLK", 0, 10), Ct);
        moves.Select(m => (m.Lot, m.ExpiryDate)).ShouldBe([("B-SOON", (DateOnly?)Soon), ("B-LATE", (DateOnly?)Later)], ignoreOrder: true);
    }

    [Fact]
    public async Task AnIssueWithoutABatchTakesTheOneThatExpiresFirstAndThenTheNext()
    {
        await StockMilkAsync("b-fefo");

        var issued = await MakeAsync("b-fefo", StockKind.Issue, "W1", null, Lot("MLK", "MAIN", 7));

        issued.IsSuccess.ShouldBeTrue(string.Join("; ", issued.Errors));
        var rows = await RowsAsync("b-fefo", "MLK");
        rows.Select(b => (b.Lot, b.Quantity)).ShouldBe([("B-LATE", 8m)]);
        issued.Value.Lines.Single().Value.ShouldBe(18.6667m); // 7 of 15 at the average 2.666667 (40 / 15)
        await using var context = database.For("b-fefo");
        var moves = await new EfRepository<StockMove>(context).ListAsync(new DocumentMovesSpec("HQ", issued.Value.Id), Ct);
        moves.Select(m => (m.Lot, m.Quantity)).ShouldBe([("B-SOON", -5m), ("B-LATE", -2m)]);
        moves.Sum(m => m.Value).ShouldBe(-18.6667m);
    }

    [Fact]
    public async Task ABatchNamedOnTheIssueIsTheOneTaken()
    {
        await StockMilkAsync("b-named");

        (await MakeAsync("b-named", StockKind.Issue, "W1", null, Lot("MLK", "MAIN", 3, batch: "B-LATE"))).IsSuccess.ShouldBeTrue();

        (await RowsAsync("b-named", "MLK")).Select(b => (b.Lot, b.Quantity)).ShouldBe([("B-SOON", 5m), ("B-LATE", 7m)], ignoreOrder: true);
    }

    [Fact]
    public async Task ExpiredStockIsNeverPickedAndOnlyAnAdjustmentTakesItOut()
    {
        await StockMilkAsync("b-exp");
        await using (var context = database.For("b-exp"))
        {
            // Posting after the soon batch has expired.
            var late = new DateOnly(2027, 4, 20);
            var draft = (await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Issue, "W1", null, late, null, null, [Lot("MLK", "MAIN", 12)]), Ct)).Value;
            var refused = await new Stock(context).Post.Handle(new PostStockDocumentCommand("HQ", draft.Id, draft.Version), Ct);
            refused.IsSuccess.ShouldBeFalse();
            refused.Errors.Single().ShouldContain("5 is expired");
        }
        await using (var context = database.For("b-exp"))
        {
            var late = new DateOnly(2027, 4, 20);
            var named = (await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Issue, "W1", null, late, null, null,
                [Lot("MLK", "MAIN", 2, batch: "B-SOON")]), Ct)).Value;
            var refused = await new Stock(context).Post.Handle(new PostStockDocumentCommand("HQ", named.Id, named.Version), Ct);
            refused.IsSuccess.ShouldBeFalse();
            refused.Errors.Single().ShouldContain("expired");

            var writeOff = (await new Stock(context).Create.Handle(new CreateStockDocumentCommand("HQ", StockKind.Adjustment, "W1", null, late, null, null,
                [Lot("MLK", "MAIN", -5, batch: "B-SOON")]), Ct)).Value;
            (await new Stock(context).Post.Handle(new PostStockDocumentCommand("HQ", writeOff.Id, writeOff.Version), Ct)).IsSuccess.ShouldBeTrue();
        }

        (await RowsAsync("b-exp", "MLK")).Select(b => b.Lot).ShouldBe(["B-LATE"]);
    }

    [Fact]
    public async Task ABatchNeedsACodeAndKeepsOneExpiryDateAndAnUntrackedItemTakesNone()
    {
        await StockMilkAsync("b-bad");

        var noBatch = await DraftAsync("b-bad", StockKind.Receipt, "W1", null, Lot("MLK", "MAIN", 1, 1m));
        noBatch.Errors.Single().ShouldContain("enter the batch");

        var otherDate = await DraftAsync("b-bad", StockKind.Receipt, "W1", null, Lot("MLK", "A1", 1, 1m, "B-LATE", Soon));
        otherDate.Errors.Single().ShouldContain("use the same expiry date");

        var pen = await DraftAsync("b-bad", StockKind.Receipt, "W1", null, Lot("PEN", "MAIN", 1, 1m, "B1"));
        pen.Errors.Single().ShouldContain("not tracked");

        var past = await DraftAsync("b-bad", StockKind.Receipt, "W1", null, Lot("MLK", "MAIN", 1, 1m, "B-OLD", new DateOnly(2027, 1, 1)));
        past.Errors.Single().ShouldContain("before the document's date");
    }

    [Fact]
    public async Task ATransferCarriesTheBatchAndItsExpiryToTheOtherWarehouse()
    {
        await StockMilkAsync("b-trf");

        (await MakeAsync("b-trf", StockKind.Transfer, "W1", "W2", Lot("MLK", "MAIN", 6, to: "MAIN"))).IsSuccess.ShouldBeTrue();

        (await RowsAsync("b-trf", "MLK", "W2")).Select(b => (b.Lot, b.ExpiryDate, b.Quantity)).ShouldBe([("B-SOON", (DateOnly?)Soon, 5m), ("B-LATE", (DateOnly?)Later, 1m)], ignoreOrder: true);
        (await RowsAsync("b-trf", "MLK", "W1")).Select(b => (b.Lot, b.Quantity)).ShouldBe([("B-LATE", 9m)]);
        (await LevelAsync("b-trf", "MLK", "W2")).Value.ShouldBe(16m + 0m, "6 of 15 at 2.666667 each is worth 16");
    }

    [Fact]
    public async Task ReversingABatchIssuePutsEachBatchBack()
    {
        await StockMilkAsync("b-rev");
        var issued = (await MakeAsync("b-rev", StockKind.Issue, "W1", null, Lot("MLK", "MAIN", 7))).Value;

        await using (var context = database.For("b-rev"))
            (await new Stock(context).Reverse.Handle(new ReverseStockDocumentCommand("HQ", issued.Id, issued.Version, Day), Ct)).IsSuccess.ShouldBeTrue();

        (await RowsAsync("b-rev", "MLK")).Select(b => (b.Lot, b.ExpiryDate, b.Quantity)).ShouldBe([("B-SOON", (DateOnly?)Soon, 5m), ("B-LATE", (DateOnly?)Later, 10m)]);
        (await LevelAsync("b-rev", "MLK")).Value.ShouldBe(40m);
    }

    [Fact]
    public async Task SerialNumbersComeInOneEachAtTheirCostAndCannotComeInTwice()
    {
        await SeedAsync("s-rcv");

        var posted = await MakeAsync("s-rcv", StockKind.Receipt, "W1", null, Lot("SN1", "MAIN", 3, 100m, serials: "a1, a2\nA3"));

        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));
        posted.Value.Lines.Single().Value.ShouldBe(300m);
        (await RowsAsync("s-rcv", "SN1")).Select(b => (b.Lot, b.Quantity, b.UnitCost)).ShouldBe([("A1", 1m, (decimal?)100m), ("A2", 1m, (decimal?)100m), ("A3", 1m, (decimal?)100m)]);

        var again = await DraftAsync("s-rcv", StockKind.Receipt, "W1", null, Lot("SN1", "A1", 1, 90m, serials: "A2"));
        again.Errors.Single().ShouldContain("already in stock");

        (await Should.ThrowAsync<DomainException>(() => DraftAsync("s-rcv", StockKind.Receipt, "W1", null, Lot("SN1", "MAIN", 2, 1m, serials: "X1"))))
            .Message.ShouldContain("serial numbers for a quantity of 2");
        (await Should.ThrowAsync<DomainException>(() => DraftAsync("s-rcv", StockKind.Receipt, "W1", null, Lot("SN1", "MAIN", 2, 1m, serials: "X1 x1"))))
            .Message.ShouldContain("listed twice");
    }

    [Fact]
    public async Task ASerialNumberIsIssuedAtTheCostItCameInAtAndTheOldestGoFirst()
    {
        await SeedAsync("s-iss");
        await MakeAsync("s-iss", StockKind.Receipt, "W1", null, Lot("SN1", "MAIN", 2, 100m, serials: "S1 S2"));
        await MakeAsync("s-iss", StockKind.Receipt, "W1", null, Lot("SN1", "MAIN", 1, 160m, serials: "S3"));

        var oldest = await MakeAsync("s-iss", StockKind.Issue, "W1", null, Lot("SN1", "MAIN", 1));
        oldest.Value.Lines.Single().Value.ShouldBe(100m);
        var named = await MakeAsync("s-iss", StockKind.Issue, "W1", null, Lot("SN1", "MAIN", 1, serials: "s3"));
        named.Value.Lines.Single().Value.ShouldBe(160m);

        (await RowsAsync("s-iss", "SN1")).Select(b => b.Lot).ShouldBe(["S2"]);
        (await LevelAsync("s-iss", "SN1")).Value.ShouldBe(100m);

        var missing = await PostRefusedAsync("s-iss", StockKind.Issue, "W1", null, Lot("SN1", "MAIN", 1, serials: "S1"));
        missing.Errors.Single().ShouldContain("S1 of SN1 is not at MAIN");
        var tooMany = await PostRefusedAsync("s-iss", StockKind.Issue, "W1", null, Lot("SN1", "MAIN", 2));
        tooMany.Errors.Single().ShouldContain("not enough");
    }

    [Fact]
    public async Task ASerialNumberTravelsWithItsCostAndComesBackWhenReversed()
    {
        await SeedAsync("s-trf");
        await MakeAsync("s-trf", StockKind.Receipt, "W1", null, Lot("SN1", "MAIN", 2, 100m, serials: "S1 S2"));

        var moved = (await MakeAsync("s-trf", StockKind.Transfer, "W1", "W2", Lot("SN1", "MAIN", 1, serials: "S2", to: "MAIN"))).Value;

        (await RowsAsync("s-trf", "SN1", "W2")).Select(b => (b.Lot, b.UnitCost)).ShouldBe([("S2", (decimal?)100m)]);
        (await RowsAsync("s-trf", "SN1", "W1")).Select(b => b.Lot).ShouldBe(["S1"]);

        await using (var context = database.For("s-trf"))
            (await new Stock(context).Reverse.Handle(new ReverseStockDocumentCommand("HQ", moved.Id, moved.Version, Day), Ct)).IsSuccess.ShouldBeTrue();

        (await RowsAsync("s-trf", "SN1", "W1")).Select(b => b.Lot).ShouldBe(["S1", "S2"], ignoreOrder: true);
        (await RowsAsync("s-trf", "SN1", "W2")).ShouldBeEmpty();
    }

    [Fact]
    public async Task TheExpiryReportListsBatchesWithStockSoonestFirstWithinTheDaysAsked()
    {
        await StockMilkAsync("b-rep");
        await MakeAsync("b-rep", StockKind.Receipt, "W2", null, Lot("MLK", "MAIN", 4, 3m, "B-W2", new DateOnly(2027, 3, 20)));
        var today = new DateOnly(2027, 3, 18);

        await using var context = database.For("b-rep");
        var handler = new ListExpiringBatchesHandler(new EfRepository<StockBalance>(context), new EfRepository<ItemCopy>(context));

        var all = (await handler.Handle(new ListExpiringBatchesQuery("HQ", null, null, today, 0, 20), Ct)).Value;
        all.Items.Select(b => (b.Batch, b.DaysLeft)).ShouldBe([("B-W2", 2), ("B-SOON", 14), ("B-LATE", 75)]);
        all.Items[0].ItemNameEn.ShouldBe("Milk");

        var month = (await handler.Handle(new ListExpiringBatchesQuery("HQ", null, 30, today, 0, 20), Ct)).Value;
        month.Total.ShouldBe(2);
        month.Items.Select(b => b.Batch).ShouldBe(["B-W2", "B-SOON"]);

        var one = (await handler.Handle(new ListExpiringBatchesQuery("HQ", "W1", null, today, 0, 20), Ct)).Value;
        one.Items.Select(b => b.Batch).ShouldBe(["B-SOON", "B-LATE"]);
    }

    // ---- Finance: the posting requests and the answers ----

    private static PostingRequested RequestOf(IEnumerable<(string Type, object Data)> published) =>
        published.Where(p => p.Type == "erp-inventory.posting-requested.v1").Select(p => (PostingRequested)p.Data).Single();

    private static Dictionary<string, decimal> Amounts(PostingRequested request) => request.Lines.ToDictionary(l => l.Role, l => l.Amount);

    /// <summary>Posts a draft with one handler, so what it published can be read.</summary>
    private async Task<(StockDocumentDto Document, List<(string Type, object Data)> Published)> PostedAsync(
        string tenant, StockKind kind, string warehouse, string? to, params StockLineInput[] lines)
    {
        var draft = await DraftAsync(tenant, kind, warehouse, to, lines);
        draft.IsSuccess.ShouldBeTrue(string.Join("; ", draft.Errors));
        await using var context = database.For(tenant);
        var stock = new Stock(context);
        var posted = await stock.Post.Handle(new PostStockDocumentCommand("HQ", draft.Value.Id, draft.Value.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));
        return (posted.Value, stock.Published);
    }

    private static IntegrationEnvelope Envelope(string type, object data) =>
        new(Guid.NewGuid(), type, "acme", "doc", DateTimeOffset.UnixEpoch, "test", "erp-finance",
            System.Text.Json.JsonSerializer.SerializeToElement(data, IntegrationEnvelope.JsonOptions));

    private static DocumentRef RefOf(StockDocumentDto document, string type, int attempt = 1, string module = "erp-inventory") =>
        new(module, type, document.Id.ToString(), attempt);

    private async Task<StockDocumentDto> ReadAsync(string tenant, int id)
    {
        await using var context = database.For(tenant);
        return (await new GetStockDocumentHandler(new EfRepository<StockDocument>(context)).Handle(new GetStockDocumentQuery("HQ", id), Ct)).Value;
    }

    [Fact]
    public async Task AReceiptAsksFinanceToBookStockAgainstGoodsReceived()
    {
        await SeedAsync("led-rcv");

        var (document, published) = await PostedAsync("led-rcv", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        var request = RequestOf(published);
        request.Document.ShouldBe(new DocumentRef("erp-inventory", "stock-receipt", document.Id.ToString(), 1));
        (request.CompanyCode, request.Currency, request.Date, request.ExchangeRate).ShouldBe(("HQ", "EGP", Day, 1m));
        Amounts(request).ShouldBe(new Dictionary<string, decimal> { ["goods-received"] = -50m, ["stock"] = 50m }, ignoreOrder: true);
        (await ReadAsync("led-rcv", document.Id)).LedgerStatus.ShouldBe(LedgerStatus.Pending);
    }

    [Fact]
    public async Task AnIssueAndAnAdjustmentUseTheirOwnCounterRole()
    {
        await SeedAsync("led-iss");
        await MakeAsync("led-iss", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        var (issue, issued) = await PostedAsync("led-iss", StockKind.Issue, "W1", null, Line("PEN", "MAIN", 4));
        var (adjustment, adjusted) = await PostedAsync("led-iss", StockKind.Adjustment, "W1", null, Line("PEN", "MAIN", -1));

        RequestOf(issued).Document.DocumentType.ShouldBe("stock-issue");
        Amounts(RequestOf(issued)).ShouldBe(new Dictionary<string, decimal> { ["stock"] = -20m, ["stock-issue"] = 20m }, ignoreOrder: true);
        RequestOf(adjusted).Document.DocumentType.ShouldBe("stock-adjustment");
        Amounts(RequestOf(adjusted)).ShouldBe(new Dictionary<string, decimal> { ["stock"] = -5m, ["stock-adjustment"] = 5m }, ignoreOrder: true);
        (issue.Id, adjustment.Id).ShouldNotBe((0, 0));
    }

    [Fact]
    public async Task ATransferBetweenWarehousesWithOneRoleSendsNothing()
    {
        await SeedAsync("led-trf");
        await MakeAsync("led-trf", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        var (document, published) = await PostedAsync("led-trf", StockKind.Transfer, "W1", "W2", Line("PEN", "MAIN", 4, to: "MAIN"));

        published.ShouldNotContain(p => p.Type == "erp-inventory.posting-requested.v1");
        (await ReadAsync("led-trf", document.Id)).LedgerStatus.ShouldBe(LedgerStatus.None);
    }

    [Fact]
    public async Task ATransferBetweenWarehousesWithTheirOwnRolesMovesTheValueBetweenThem()
    {
        await SeedAsync("led-trf2");
        await using (var context = database.For("led-trf2"))
        {
            var branch = await new EfRepository<Warehouse>(context).FirstOrDefaultAsync(new WarehouseByCodeSpec("HQ", "W2"), Ct);
            branch!.Update("Branch", null, true, "Stock-Branch");
            await context.SaveChangesAsync(Ct);
        }
        await MakeAsync("led-trf2", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        var (document, published) = await PostedAsync("led-trf2", StockKind.Transfer, "W1", "W2", Line("PEN", "MAIN", 4, to: "MAIN"));

        var request = RequestOf(published);
        request.Document.DocumentType.ShouldBe("stock-transfer");
        Amounts(request).ShouldBe(new Dictionary<string, decimal> { ["stock"] = -20m, ["stock-branch"] = 20m }, ignoreOrder: true);
        (await ReadAsync("led-trf2", document.Id)).LedgerStatus.ShouldBe(LedgerStatus.Pending);
    }

    [Fact]
    public async Task AReversalAsksForTheOppositeAmountsAsADocumentOfItsOwn()
    {
        await SeedAsync("led-rev");
        var (receipt, _) = await PostedAsync("led-rev", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        await using var context = database.For("led-rev");
        var stock = new Stock(context);
        var reversed = await stock.Reverse.Handle(new ReverseStockDocumentCommand("HQ", receipt.Id, receipt.Version, Day), Ct);

        reversed.IsSuccess.ShouldBeTrue(string.Join("; ", reversed.Errors));
        var request = RequestOf(stock.Published);
        request.Document.ShouldBe(new DocumentRef("erp-inventory", "stock-receipt", reversed.Value.Id.ToString(), 1));
        request.Document.DocumentId.ShouldNotBe(receipt.Id.ToString());
        Amounts(request).ShouldBe(new Dictionary<string, decimal> { ["goods-received"] = 50m, ["stock"] = -50m }, ignoreOrder: true);
        reversed.Value.LedgerStatus.ShouldBe(LedgerStatus.Pending);
    }

    [Fact]
    public async Task FinancesAnswersShowOnTheDocument()
    {
        await SeedAsync("led-ans");
        var (booked, _) = await PostedAsync("led-ans", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));
        var (refused, _) = await PostedAsync("led-ans", StockKind.Receipt, "W1", null, Line("INK", "MAIN", 1, 2m));

        await using (var context = database.For("led-ans"))
        {
            var stock = new Stock(context);
            await stock.Booked.HandleAsync(Envelope("erp-finance.entry-posted.v1",
                new EntryPosted(RefOf(booked, "stock-receipt"), "HQ", "JV-2027-000001", Day)), Ct);
            await stock.Refused.HandleAsync(Envelope("erp-finance.posting-rejected.v1",
                new PostingRejected(RefOf(refused, "stock-receipt"), "HQ", "period-closed", "The period is closed.")), Ct);
            await context.SaveChangesAsync(Ct);
        }

        var one = await ReadAsync("led-ans", booked.Id);
        (one.LedgerStatus, one.LedgerEntry).ShouldBe((LedgerStatus.Posted, "JV-2027-000001"));
        var two = await ReadAsync("led-ans", refused.Id);
        (two.LedgerStatus, two.LedgerCode, two.LedgerReason).ShouldBe((LedgerStatus.Rejected, "period-closed", "The period is closed."));
        two.Status.ShouldBe(StockStatus.Posted); // the stock stands
        (await LevelAsync("led-ans", "INK")).Quantity.ShouldBe(1m);
    }

    [Fact]
    public async Task AnAnswerAboutAnOlderSendOrAnotherModuleChangesNothing()
    {
        await SeedAsync("led-old");
        var (document, _) = await PostedAsync("led-old", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        await using (var context = database.For("led-old"))
        {
            var stock = new Stock(context);
            await stock.Booked.HandleAsync(Envelope("erp-finance.entry-posted.v1",
                new EntryPosted(RefOf(document, "stock-receipt", attempt: 7), "HQ", "JV-1", Day)), Ct);
            await stock.Booked.HandleAsync(Envelope("erp-finance.entry-posted.v1",
                new EntryPosted(RefOf(document, "stock-receipt", module: "erp-purchasing"), "HQ", "JV-2", Day)), Ct);
            await stock.Refused.HandleAsync(Envelope("erp-finance.posting-rejected.v1",
                new PostingRejected(new DocumentRef("erp-inventory", "stock-receipt", "not-a-number", 1), "HQ", "x", "x")), Ct);
            await context.SaveChangesAsync(Ct);
        }

        (await ReadAsync("led-old", document.Id)).LedgerStatus.ShouldBe(LedgerStatus.Pending);
    }

    [Fact]
    public async Task ARefusedDocumentIsSentAgainAsTheNextAttemptAndOnlyThen()
    {
        await SeedAsync("led-retry");
        var (document, _) = await PostedAsync("led-retry", StockKind.Receipt, "W1", null, Line("PEN", "MAIN", 10, 5m));

        await using (var context = database.For("led-retry"))
        {
            var early = await new Stock(context).Retry.Handle(new RetryLedgerCommand("HQ", document.Id), Ct);
            early.Status.ShouldBe(ResultStatus.Conflict); // still pending: nothing to send again
        }
        await using (var context = database.For("led-retry"))
        {
            await new Stock(context).Refused.HandleAsync(Envelope("erp-finance.posting-rejected.v1",
                new PostingRejected(RefOf(document, "stock-receipt"), "HQ", "missing-rule", "No rule.")), Ct);
            await context.SaveChangesAsync(Ct);
        }

        await using var again = database.For("led-retry");
        var stock = new Stock(again);
        var retried = await stock.Retry.Handle(new RetryLedgerCommand("HQ", document.Id), Ct);

        retried.IsSuccess.ShouldBeTrue(string.Join("; ", retried.Errors));
        retried.Value.LedgerStatus.ShouldBe(LedgerStatus.Pending);
        var request = RequestOf(stock.Published);
        request.Document.ShouldBe(new DocumentRef("erp-inventory", "stock-receipt", document.Id.ToString(), 2));
        Amounts(request).ShouldBe(new Dictionary<string, decimal> { ["goods-received"] = -50m, ["stock"] = 50m }, ignoreOrder: true);
        again.ChangeTracker.Clear();

        // The refusal of the first send arrives late: it is about attempt 1, so it changes nothing.
        await using (var late = database.For("led-retry"))
        {
            await new Stock(late).Refused.HandleAsync(Envelope("erp-finance.posting-rejected.v1",
                new PostingRejected(RefOf(document, "stock-receipt"), "HQ", "missing-rule", "No rule.")), Ct);
            await late.SaveChangesAsync(Ct);
        }
        (await ReadAsync("led-retry", document.Id)).LedgerStatus.ShouldBe(LedgerStatus.Pending);
    }

    private sealed class Caller(string user) : IAccessScopes
    {
        public string? UserId => user;
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(true);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string>? resourceScopes = null, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class NoEvents : IIntegrationEvents
    {
        public List<(string Type, object Data)> Published { get; } = [];

        public IntegrationEnvelope Publish(string type, object data, string subject, string? unitPath = null, string? orgId = null)
        {
            Published.Add((type, data));
            return null!;
        }
    }

    private sealed class NoCompanies : ICompanyLookup
    {
        public Task<CompanyInfo?> FindAsync(string code, CancellationToken ct) => Task.FromResult<CompanyInfo?>(null);
    }
}
