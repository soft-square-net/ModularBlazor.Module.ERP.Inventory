using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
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

/// <summary>
/// Manufacturing's requests handled as the platform's inbox runs them: a transaction, the handler, one save, a commit. A refused request
/// leaves no stock behind, the same request again gets the same answer and is never posted twice.
/// </summary>
public sealed class ProductionTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);
    private const string Order = "WO-2027-000001";

    private sealed class NoCompanies : ICompanyLookup
    {
        public Task<CompanyInfo?> FindAsync(string code, CancellationToken ct) => Task.FromResult<CompanyInfo?>(null);
    }

    private async Task SeedAsync(string tenant, bool negative = false)
    {
        await using var context = database.For(tenant);
        context.Add(CompanyCopy.Create("HQ", "HQ", "HQ", "EGP", true, 1));
        context.Add(ItemCopy.Create("PAPER", "Paper", "ورق", "PCS", true, Tracking.None, null, true, 1));
        context.Add(ItemCopy.Create("BOOK", "Book", "كتاب", "PCS", true, Tracking.Batch, null, true, 1));
        context.Add(Warehouse.Create("HQ", "W1", "Main", null));
        await context.SaveChangesAsync(Ct);
        if (negative) { }
        // 100 paper at 3 = 300 in stock
        await RunAsync(tenant, (c, p) => p.ProcessAsync(StockKind.Receipt, "HQ", "seed:1", "SEED-1", "W1", Day, [new("PAPER", "MAIN", null, 100, 3m)], Ct));
    }

    /// <summary>One inbox delivery: a transaction, the work, one save, a commit.</summary>
    private async Task RunAsync(string tenant, Func<InventoryDbContext, ProductionRequestProcessor, Task> work)
    {
        await using var context = database.For(tenant);
        var events = new IntegrationEvents<InventoryDbContext>(context, new IntegrationEventContext(),
            new IntegrationEventsSettings<InventoryDbContext>(new IntegrationEventsOptions { Source = "erp-inventory" }));
        var store = new StockStore(context);
        var warehouses = new EfRepository<Warehouse>(context);
        var processor = new ProductionRequestProcessor(
            new EfRepository<StockDocument>(context), new EfRepository<ProductionRequest>(context), new EfRepository<StockSettings>(context), warehouses,
            new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies()),
            new StockPoster(new EfRepository<ItemCopy>(context), warehouses, new EfRepository<StockBalance>(context), store, new EfRepository<OrderCopy>(context),
                new EfRepository<OrderTolerance>(context), new EfRepository<SalesOrderCopy>(context)),
            store, new StockNumbers(context), events, TimeProvider.System);

        context.ChangeTracker.Clear();
        await using var transaction = await context.Database.BeginTransactionAsync(Ct);
        await work(context, processor);
        await context.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
    }

    private Task IssueAsync(string tenant, string request, decimal quantity, string order = Order) =>
        RunAsync(tenant, (c, p) => p.ProcessAsync(StockKind.Issue, "hq", request, order, "w1", Day, [new("PAPER", "MAIN", null, quantity, null)], Ct));

    private async Task<List<ProductionAnswered>> AnswersAsync(string tenant)
    {
        await using var context = database.For(tenant);
        return [.. (await context.Set<OutboxMessage>().Where(m => m.TenantId == context.CurrentTenantId && m.Type == InventoryEvents.ProductionAnswered).ToListAsync(Ct))
            .Select(m => JsonSerializer.Deserialize<IntegrationEnvelope>(m.Envelope, IntegrationEnvelope.JsonOptions)!.DataAs<ProductionAnswered>()).Where(a => a.OrderNumber == Order)];
    }

    [Fact]
    public async Task AnIssueTakesTheMaterialsOutAtTheAverageCostAndAnswersWithTheMovesAndTheDocument()
    {
        await SeedAsync("prod1");

        await IssueAsync("prod1", "WO:1", 40);

        await using var context = database.For("prod1");
        var document = await context.StockDocuments.Include(d => d.Lines).SingleAsync(d => d.ProductionOrder == Order, Ct);
        var answer = (await AnswersAsync("prod1")).Single();
        var level = await context.StockLevels.SingleAsync(l => l.ItemCode == "PAPER", Ct);

        (document.Kind, document.Status, document.WarehouseCode, document.Reference, document.LedgerStatus).ShouldBe((StockKind.Issue, StockStatus.Posted, "W1", Order, LedgerStatus.Pending));
        (answer.Posted, answer.Kind, answer.DocumentNumber, answer.OrderNumber).ShouldBe((true, "issue", document.Number, Order));
        answer.Moves.ShouldBe([new ProductionMoved("PAPER", "", 40m, 120m)]);
        (level.Quantity, level.Value).ShouldBe((60m, 180m));
        LedgerRequests.TypeOf(document).ShouldBe("production-issue");
    }

    [Fact]
    public async Task ARefusedIssueLeavesNoStockNoDocumentAndTheAnswerSaysWhy()
    {
        await SeedAsync("prod2");

        await IssueAsync("prod2", "WO:1", 500); // only 100 in stock

        await using var context = database.For("prod2");
        var answer = (await AnswersAsync("prod2")).Single();
        var level = await context.StockLevels.SingleAsync(l => l.ItemCode == "PAPER", Ct);

        answer.Posted.ShouldBeFalse();
        answer.Reason.ShouldNotBeNull().ShouldContain("not enough");
        (level.Quantity, level.Value).ShouldBe((100m, 300m));
        (await context.StockDocuments.CountAsync(d => d.ProductionOrder == Order, Ct)).ShouldBe(0);
        (await context.StockMoves.CountAsync(m => m.Quantity < 0, Ct)).ShouldBe(0);
        (await context.ProductionRequests.SingleAsync(r => r.RequestId == "WO:1", Ct)).IsPosted.ShouldBeFalse();
    }

    [Fact]
    public async Task TheSameRequestAgainIsAnsweredAgainAndNeverPostedTwice()
    {
        await SeedAsync("prod3");

        await IssueAsync("prod3", "WO:1", 10);
        await IssueAsync("prod3", "WO:1", 10);

        await using var context = database.For("prod3");
        var answers = await AnswersAsync("prod3");

        answers.Count.ShouldBe(2);
        answers[1].ShouldBe(answers[0], new ProductionAnsweredComparer());
        (await context.StockDocuments.CountAsync(d => d.ProductionOrder == Order, Ct)).ShouldBe(1);
        (await context.StockLevels.SingleAsync(l => l.ItemCode == "PAPER", Ct)).Quantity.ShouldBe(90m);
    }

    private sealed class ProductionAnsweredComparer : IEqualityComparer<ProductionAnswered>
    {
        public bool Equals(ProductionAnswered? a, ProductionAnswered? b) =>
            a is not null && b is not null && (a.RequestId, a.Posted, a.DocumentNumber, a.Reason) == (b.RequestId, b.Posted, b.DocumentNumber, b.Reason)
            && a.Moves.SequenceEqual(b.Moves);

        public int GetHashCode(ProductionAnswered obj) => obj.RequestId.GetHashCode();
    }

    [Fact]
    public async Task AReceiptBringsTheFinishedBatchInAtTheCostSentAndATrackedItemWithoutABatchIsRefused()
    {
        await SeedAsync("prod4");

        await RunAsync("prod4", (c, p) => p.ProcessAsync(StockKind.Receipt, "HQ", "WO:2", Order, "W1", Day, [new("BOOK", "MAIN", null, 20, 7.5m)], Ct)); // no batch
        await RunAsync("prod4", (c, p) => p.ProcessAsync(StockKind.Receipt, "HQ", "WO:3", Order, "W1", Day, [new("BOOK", "MAIN", null, 20, 7.5m, "B1", new DateOnly(2028, 1, 1))], Ct));

        await using var context = database.For("prod4");
        var answers = await AnswersAsync("prod4");
        var refused = answers.Single(a => a.RequestId == "WO:2");
        var posted = answers.Single(a => a.RequestId == "WO:3");
        var document = await context.StockDocuments.SingleAsync(d => d.Number == posted.DocumentNumber, Ct);

        refused.Posted.ShouldBeFalse();
        refused.Reason.ShouldNotBeNull().ShouldContain("batch");
        posted.Moves.ShouldBe([new ProductionMoved("BOOK", "B1", 20m, 150m)]);
        (document.Kind, LedgerRequests.TypeOf(document)).ShouldBe((StockKind.Receipt, "production-receipt"));
        (await context.StockLevels.SingleAsync(l => l.ItemCode == "BOOK", Ct)).Value.ShouldBe(150m);
    }

    [Fact]
    public async Task TheLedgerRequestNamesTheProductionTypeWithWorkInProgressAsTheCounterRole()
    {
        await SeedAsync("prod5");

        await IssueAsync("prod5", "WO:1", 10);

        await using var context = database.For("prod5");
        var request = (await context.Set<OutboxMessage>().Where(m => m.TenantId == context.CurrentTenantId && m.Type == "erp-inventory.posting-requested.v1").ToListAsync(Ct))
            .Select(m => JsonSerializer.Deserialize<IntegrationEnvelope>(m.Envelope, IntegrationEnvelope.JsonOptions)!.DataAs<PostingRequested>())
            .Single(r => r.Document.DocumentType == "production-issue" && r.Description!.StartsWith("ISS-"));

        request.Lines.Select(l => (l.Role, l.Amount)).ShouldBe([("stock", -30m), ("work-in-progress", 30m)]);
    }
}
