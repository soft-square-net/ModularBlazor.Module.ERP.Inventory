using Ardalis.Result;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.Infrastructure.Data;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;
using ModularBlazor.Module.ERP.Inventory.UseCases.Stock;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

/// <summary>Stock documents as the handlers run them, on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed class StockTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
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

        public StockPoster Poster => new(new EfRepository<ItemCopy>(context), new EfRepository<Warehouse>(context), _store);

        public CreateStockDocumentHandler Create => new(new EfRepository<StockDocument>(context),
            new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies()), Poster, new Caller(user));

        public UpdateStockDocumentHandler Update => new(new EfRepository<StockDocument>(context), Poster);

        public DeleteStockDocumentHandler Delete => new(new EfRepository<StockDocument>(context));

        public PostStockDocumentHandler Post => new(new EfRepository<StockDocument>(context), new EfRepository<StockSettings>(context), Poster, _store,
            new StockNumbers(context), new Transactions(context), _events, new Caller(user), TimeProvider.System);

        public ReverseStockDocumentHandler Reverse => new(new EfRepository<StockDocument>(context), new EfRepository<StockMove>(context),
            new EfRepository<StockSettings>(context), Poster, _store, new StockNumbers(context), new Transactions(context), _events, new Caller(user),
            TimeProvider.System);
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
