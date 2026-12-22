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
using ModularBlazor.Module.ERP.Inventory.UseCases.Warehouses;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

/// <summary>
/// With the platform's real integration events: the repositories save on add and update, and the outbox row is written by that save, so a handler must publish BEFORE it saves.
/// A handler that publishes after its save leaves the event unwritten (nothing saves again), and no other module ever hears of it. The other tests use a recording fake and cannot see this.
/// </summary>
public sealed class EventsAreWrittenTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);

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

    [Fact]
    public async Task WarehouseChangesStockPostingsAndResendsWriteTheirEventsToTheOutbox()
    {
        await using var context = database.For("outbox1");
        context.Add(CompanyCopy.Create("HQ", "HQ", "HQ", "EGP", true, 1));
        context.Add(ItemCopy.Create("PEN", "Pen", "قلم", "PCS", true, Tracking.None, null, true, 1));
        var main = Warehouse.Create("HQ", "W1", "Main", null);
        main.AddLocation("A1", "Rack A1", null);
        context.Add(main);
        await context.SaveChangesAsync(Ct); // the seed publishes nothing
        var events = new IntegrationEvents<InventoryDbContext>(context, new IntegrationEventContext(), new IntegrationEventsSettings<InventoryDbContext>(new IntegrationEventsOptions { Source = "erp-inventory" }));
        var companies = new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies());
        var warehouses = new EfRepository<Warehouse>(context);

        var created = await new CreateWarehouseHandler(warehouses, companies, events).Handle(new CreateWarehouseCommand("HQ", "W2", "Branch", null), Ct);
        context.ChangeTracker.Clear(); // as a new request would: an event a handler left unsaved must not ride on the next handler's save
        await new UpdateWarehouseHandler(warehouses, events).Handle(new UpdateWarehouseCommand("HQ", "W2", created.Value.Version, "Branch 2", null, true), Ct);
        context.ChangeTracker.Clear();

        var store = new StockStore(context);
        var poster = new StockPoster(new EfRepository<ItemCopy>(context), warehouses, new EfRepository<StockBalance>(context), store,
            new EfRepository<OrderCopy>(context), new EfRepository<OrderTolerance>(context), new EfRepository<SalesOrderCopy>(context));
        var access = new Access();
        var documents = new EfRepository<StockDocument>(context);
        var draft = (await new CreateStockDocumentHandler(documents, companies, poster, new EfRepository<OrderCopy>(context), new EfRepository<SalesOrderCopy>(context), access)
            .Handle(new CreateStockDocumentCommand("HQ", StockKind.Receipt, "W1", null, Day, "ref", null, [new StockLineInput("PEN", "MAIN", null, 10m, 5m)]), Ct)).Value;
        var posted = await new PostStockDocumentHandler(documents, new EfRepository<StockSettings>(context), warehouses, companies, poster, store, new StockNumbers(context),
            new Transactions(context), events, access, TimeProvider.System, new EfRepository<OrderCopy>(context), new EfRepository<OrderTolerance>(context), new EfRepository<SalesOrderCopy>(context))
            .Handle(new PostStockDocumentCommand("HQ", draft.Id, draft.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(string.Join("; ", posted.Errors));
        context.ChangeTracker.Clear();

        // Finance refuses the posting; the answer is saved as the platform's event runner would, then the accountant sends it again.
        var refusal = new IntegrationEnvelope(Guid.NewGuid(), "erp-finance.posting-rejected.v1", "outbox1", "doc", DateTimeOffset.UnixEpoch, "test", "erp-finance",
            System.Text.Json.JsonSerializer.SerializeToElement(new PostingRejected(new DocumentRef("erp-inventory", "stock-receipt", draft.Id.ToString(), 1), "HQ", "missing-rule", "No rule."), IntegrationEnvelope.JsonOptions));
        await new PostingRejectedHandler(documents).HandleAsync(refusal, Ct);
        await context.SaveChangesAsync(Ct);
        context.ChangeTracker.Clear();
        var again = await new RetryLedgerHandler(documents, new EfRepository<StockMove>(context), warehouses, companies, events).Handle(new RetryLedgerCommand("HQ", draft.Id), Ct);
        again.IsSuccess.ShouldBeTrue(string.Join("; ", again.Errors));

        context.ChangeTracker.Clear(); // what the handlers saved, and nothing more: no SaveChanges of the test's own
        var written = await context.Set<OutboxMessage>().Select(m => m.Type).ToListAsync(Ct);
        written.Count(t => t == InventoryEvents.WarehouseChanged).ShouldBe(2);
        written.Count(t => t == InventoryEvents.StockPosted).ShouldBe(1);
        written.Count(t => t == "erp-inventory.posting-requested.v1").ShouldBe(2); // the posting, and the resend
    }
}
