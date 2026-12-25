using System.Globalization;
using Ardalis.Result;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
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
/// Replay with the platform's real integration events and outbox: the events it writes are the ones posting wrote (the same builders), for posted documents only,
/// and nothing else changes. Each step uses a context of its own, as a request would.
/// </summary>
public sealed class ReplayTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);
    private const string Order = "SO-2027-000001";

    private sealed class NoCompanies : ICompanyLookup
    {
        public Task<CompanyInfo?> FindAsync(string code, CancellationToken ct) => Task.FromResult<CompanyInfo?>(null);
    }

    private sealed class Access : IAccessScopes
    {
        public string? UserId => "mona";
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(true);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string>? resourceScopes = null, CancellationToken ct = default) => Task.FromResult(true);
    }

    /// <summary>The handlers' collaborators on one context, with the real events.</summary>
    private sealed class Kit(InventoryDbContext context, string tenant)
    {
        public IIntegrationEvents Events { get; } = new IntegrationEvents<InventoryDbContext>(context, new IntegrationEventContext(),
            new IntegrationEventsSettings<InventoryDbContext>(new IntegrationEventsOptions { Source = "erp-inventory" }));
        public EfRepository<StockDocument> Documents { get; } = new(context);
        public EfRepository<Warehouse> Warehouses { get; } = new(context);
        public EfRepository<OrderCopy> Orders { get; } = new(context);
        public EfRepository<SalesOrderCopy> SalesOrders { get; } = new(context);
        public CompanyDirectory Companies { get; } = new(new EfRepository<CompanyCopy>(context), new NoCompanies());
        public IStockStore Store { get; } = new StockStore(context);

        public StockPoster Poster => new(new EfRepository<ItemCopy>(context), Warehouses, new EfRepository<StockBalance>(context), Store, Orders,
            new EfRepository<OrderTolerance>(context), SalesOrders);

        public string Tenant => tenant;
    }

    private async Task SeedAsync(string tenant)
    {
        await using var context = database.For(tenant);
        context.Add(CompanyCopy.Create("HQ", "HQ", "HQ", "EGP", true, 1));
        context.Add(ItemCopy.Create("PEN", "Pen", "قلم", "PCS", true, Tracking.None, null, true, 1));
        context.Add(ItemCopy.Create("INK", "Ink", "حبر", "PCS", true, Tracking.None, null, true, 1));
        var main = Warehouse.Create("HQ", "W1", "Main", null);
        main.AddLocation("A1", "Rack A1", null);
        context.Add(main);
        context.Add(SalesOrderCopy.Create("HQ", Order, 0, "Approved", "CUS", [(1, "PEN", 6m, 0m)], 1));
        await context.SaveChangesAsync(Ct); // the seed publishes nothing
    }

    private static StockLineInput Line(string item, decimal quantity, decimal? cost = null, int? orderLine = null) => new(item, "MAIN", null, quantity, cost, OrderLine: orderLine);

    private async Task<StockDocumentDto> DraftAsync(string tenant, StockKind kind, string? order, params StockLineInput[] lines)
    {
        await using var context = database.For(tenant);
        var kit = new Kit(context, tenant);
        var made = await new CreateStockDocumentHandler(kit.Documents, kit.Companies, kit.Poster, kit.Orders, kit.SalesOrders, new Access())
            .Handle(new CreateStockDocumentCommand("HQ", kind, "W1", null, Day, null, null, lines, order), Ct);
        made.IsSuccess.ShouldBeTrue(string.Join("; ", made.Errors));
        return made.Value;
    }

    private async Task<StockDocumentDto> PostedAsync(string tenant, StockKind kind, string? order, params StockLineInput[] lines)
    {
        var draft = await DraftAsync(tenant, kind, order, lines);
        await using var context = database.For(tenant);
        var kit = new Kit(context, tenant);
        var posted = await new PostStockDocumentHandler(kit.Documents, new EfRepository<StockSettings>(context), kit.Warehouses, kit.Companies, kit.Poster, kit.Store,
            new StockNumbers(context), new Transactions(context), kit.Events, new Access(), TimeProvider.System, kit.Orders, new EfRepository<OrderTolerance>(context), kit.SalesOrders)
            .Handle(new PostStockDocumentCommand("HQ", draft.Id, draft.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));
        return posted.Value;
    }

    private async Task<StockDocumentDto> ReversedAsync(string tenant, StockDocumentDto posted)
    {
        await using var context = database.For(tenant);
        var kit = new Kit(context, tenant);
        var reversed = await new ReverseStockDocumentHandler(kit.Documents, new EfRepository<StockMove>(context), new EfRepository<StockSettings>(context), kit.Warehouses, kit.Companies,
            kit.Poster, kit.Store, new StockNumbers(context), new Transactions(context), kit.Events, new Access(), TimeProvider.System, kit.Orders, kit.SalesOrders)
            .Handle(new ReverseStockDocumentCommand("HQ", posted.Id, posted.Version, Day), Ct);
        reversed.IsSuccess.ShouldBeTrue(string.Join("; ", reversed.Errors));
        return reversed.Value;
    }

    /// <summary>Posts two receipts, a delivery against the Sales order and its reversal, and leaves a draft. Four posted documents, two of them deliveries.</summary>
    private async Task<StockDocumentDto> MakeHistoryAsync(string tenant)
    {
        await EmptyOutboxAsync(tenant); // the tenants share one database: start without what other tests left
        await SeedAsync(tenant);
        await PostedAsync(tenant, StockKind.Receipt, null, Line("PEN", 10, 4m));
        await PostedAsync(tenant, StockKind.Receipt, null, Line("INK", 5, 1m));
        await DraftAsync(tenant, StockKind.Receipt, null, Line("PEN", 1, 4m)); // never posted: nothing left the module
        var delivery = await PostedAsync(tenant, StockKind.Issue, Order, Line("PEN", 4, orderLine: 1));
        return await ReversedAsync(tenant, delivery);
    }

    /// <summary>What the outbox holds of the two events replay sends, by type and subject, the data with its numbers written alike (the database keeps four decimals, the posting did not).</summary>
    private async Task<SortedDictionary<string, string>> ReplayedEventsAsync(string tenant)
    {
        await using var context = database.For(tenant);
        var rows = await context.Set<OutboxMessage>().ToListAsync(Ct);
        return new SortedDictionary<string, string>(rows.Select(r => IntegrationEnvelope.Parse(r.Envelope))
            .Where(e => e.Type is InventoryEvents.StockPosted or InventoryEvents.OrderDelivery)
            .ToDictionary(e => $"{e.Type} {e.Subject}", e => Canon(e.Data)));
    }

    private static string Canon(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => e.GetDecimal().ToString("0.############################", CultureInfo.InvariantCulture),
        JsonValueKind.Array => "[" + string.Join(",", e.EnumerateArray().Select(Canon)) + "]",
        JsonValueKind.Object => "{" + string.Join(",", e.EnumerateObject().Select(p => $"\"{p.Name}\":{Canon(p.Value)}")) + "}",
        _ => e.GetRawText()
    };

    private async Task EmptyOutboxAsync(string tenant)
    {
        await using var context = database.For(tenant);
        await context.Set<OutboxMessage>().ExecuteDeleteAsync(Ct);
    }

    private async Task<Result<ReplayEventsResult>> ReplayAsync(string tenant, string company = "HQ", int after = 0, int take = ReplayEventsHandler.DefaultTake)
    {
        await using var context = database.For(tenant);
        var kit = new Kit(context, tenant);
        return await new ReplayEventsHandler(kit.Documents, new EfRepository<StockMove>(context), new EfRepository<CompanyCopy>(context), kit.Events, new EfRepository<Warehouse>(context))
            .Handle(new ReplayEventsCommand(company, after, take), Ct);
    }

    private async Task<Dictionary<int, int>> VersionsAsync(string tenant)
    {
        await using var context = database.For(tenant);
        return await context.Set<StockDocument>().ToDictionaryAsync(d => d.Id, d => d.Version, Ct);
    }

    [Fact]
    public async Task ReplaySendsTheSameEventsPostingWroteForPostedDocumentsOnlyAndChangesNothing()
    {
        await MakeHistoryAsync("rpl1");
        var posting = await ReplayedEventsAsync("rpl1");
        posting.Count(e => e.Key.StartsWith(InventoryEvents.StockPosted)).ShouldBe(4); // two receipts, the delivery, its reversal: not the draft
        posting.Count(e => e.Key.StartsWith(InventoryEvents.OrderDelivery)).ShouldBe(2); // the delivery and its reversal
        var versions = await VersionsAsync("rpl1");
        await EmptyOutboxAsync("rpl1"); // as if the past events were long gone (the outbox is emptied a week after sending)
        (await ReplayedEventsAsync("rpl1")).ShouldBeEmpty();

        var replayed = await ReplayAsync("rpl1");

        replayed.IsSuccess.ShouldBeTrue(string.Join("; ", replayed.Errors));
        replayed.Value.ShouldBe(new ReplayEventsResult(4, 2, null, 1));
        var again = await ReplayedEventsAsync("rpl1");
        again.Keys.ShouldBe(posting.Keys);
        foreach (var (key, data) in posting) again[key].ShouldBe(data, key);
        (await VersionsAsync("rpl1")).ShouldBe(versions); // nothing but the outbox was written
    }

    [Fact]
    public async Task ReplayGoesByPageAndAPageEndsWhereTheNextBegins()
    {
        await MakeHistoryAsync("rpl2");
        await EmptyOutboxAsync("rpl2");

        var first = await ReplayAsync("rpl2", take: 3);
        first.IsSuccess.ShouldBeTrue();
        first.Value.StockDocuments.ShouldBe(3);
        first.Value.Next.ShouldNotBeNull();

        var second = await ReplayAsync("rpl2", after: first.Value.Next!.Value, take: 3);
        second.IsSuccess.ShouldBeTrue();
        second.Value.StockDocuments.ShouldBe(1); // the fourth posted document; fewer than asked for: that was the last
        second.Value.Next.ShouldBeNull();
        (first.Value.OrderDeliveries + second.Value.OrderDeliveries).ShouldBe(2);

        var all = await ReplayedEventsAsync("rpl2");
        all.Count(e => e.Key.StartsWith(InventoryEvents.StockPosted)).ShouldBe(4); // each once: the pages do not overlap
        all.Count(e => e.Key.StartsWith(InventoryEvents.OrderDelivery)).ShouldBe(2);
    }

    [Fact]
    public async Task ACompanyThatIsNotKnownIsRefusedAndOneWithoutPostedDocumentsSendsNothing()
    {
        await EmptyOutboxAsync("rpl3");
        await SeedAsync("rpl3");
        await DraftAsync("rpl3", StockKind.Receipt, null, Line("PEN", 1, 4m));
        await EmptyOutboxAsync("rpl3");

        (await ReplayAsync("rpl3", "ZZ")).Status.ShouldBe(ResultStatus.NotFound);
        var none = await ReplayAsync("rpl3");

        none.IsSuccess.ShouldBeTrue();
        none.Value.ShouldBe(new ReplayEventsResult(0, 0, null, 1));
        (await ReplayedEventsAsync("rpl3")).ShouldBeEmpty();
    }
}
