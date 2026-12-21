using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;

namespace ModularBlazor.Module.ERP.Inventory.IntegrationTests.Data;

/// <summary>The mappings and specifications on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed class InventoryDataTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheMigrationsBuildTheDatabaseTheModelDescribes()
    {
        await using var context = database.For("acme");

        (await context.Database.GetPendingMigrationsAsync(Ct)).ShouldBeEmpty();
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task KeepsAWarehouseWithItsLocationsAndVersion()
    {
        await using (var context = database.For("wh"))
            await new EfRepository<Warehouse>(context).AddAsync(Warehouse.Create("HQ", "W1", "Main store", "المخزن"), Ct);

        await using (var context = database.For("wh"))
        {
            var repository = new EfRepository<Warehouse>(context);
            var warehouse = (await repository.FirstOrDefaultAsync(new WarehouseByCodeSpec("HQ", "W1"), Ct))!;
            warehouse.AddLocation("A1", "Rack A1", "رف");
            await repository.UpdateAsync(warehouse, Ct);
        }

        await using var read = database.For("wh");
        var saved = (await new EfRepository<Warehouse>(read).FirstOrDefaultAsync(new WarehouseByCodeSpec("HQ", "W1"), Ct))!;
        saved.Locations.Select(l => l.Code).Order().ShouldBe(["A1", "MAIN"]);
        (saved.Version, saved.NameAr).ShouldBe((1, "المخزن"));
    }

    [Fact]
    public async Task ACodeIsUniquePerCompanyAndTenant()
    {
        await using (var context = database.For("uniq-a"))
        {
            await new EfRepository<Warehouse>(context).AddAsync(Warehouse.Create("HQ", "W", "One", null), Ct);
            await new EfRepository<Warehouse>(context).AddAsync(Warehouse.Create("BR", "W", "Other company", null), Ct);
        }
        await using (var context = database.For("uniq-b"))
            await new EfRepository<Warehouse>(context).AddAsync(Warehouse.Create("HQ", "W", "Other tenant", null), Ct);

        await Should.ThrowAsync<Exception>(async () =>
        {
            await using var context = database.For("uniq-a");
            await new EfRepository<Warehouse>(context).AddAsync(Warehouse.Create("HQ", "W", "Again", null), Ct);
        });

        await using var read = database.For("uniq-a");
        (await new EfRepository<Warehouse>(read).ListAsync(new WarehousesSpec("HQ"), Ct)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ALostRaceOnAWarehouseIsRefused()
    {
        await using (var context = database.For("race"))
            await new EfRepository<Warehouse>(context).AddAsync(Warehouse.Create("HQ", "W", "Store", null), Ct);

        await using var first = database.For("race");
        await using var second = database.For("race");
        var one = (await new EfRepository<Warehouse>(first).FirstOrDefaultAsync(new WarehouseByCodeSpec("HQ", "W"), Ct))!;
        var two = (await new EfRepository<Warehouse>(second).FirstOrDefaultAsync(new WarehouseByCodeSpec("HQ", "W"), Ct))!;
        one.Update("First", null, true);
        two.Update("Second", null, true);
        await new EfRepository<Warehouse>(first).UpdateAsync(one, Ct);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => new EfRepository<Warehouse>(second).UpdateAsync(two, Ct));
    }

    [Fact]
    public async Task SettingsAreOnePerCompany()
    {
        await using (var context = database.For("settings"))
            await new EfRepository<StockSettings>(context).AddAsync(StockSettings.Create("HQ", true), Ct);

        await using (var context = database.For("settings"))
        {
            var repository = new EfRepository<StockSettings>(context);
            var settings = (await repository.FirstOrDefaultAsync(new StockSettingsSpec("HQ"), Ct))!;
            settings.Update(false);
            await repository.UpdateAsync(settings, Ct);
        }

        await using var read = database.For("settings");
        var saved = (await new EfRepository<StockSettings>(read).FirstOrDefaultAsync(new StockSettingsSpec("HQ"), Ct))!;
        (saved.AllowNegativeStock, saved.Version).ShouldBe((false, 1));
        await Should.ThrowAsync<Exception>(async () =>
        {
            await using var context = database.For("settings");
            await new EfRepository<StockSettings>(context).AddAsync(StockSettings.Create("HQ", false), Ct);
        });
    }

    [Fact]
    public async Task ItemCopiesPageAndSearchAndKeepTheirTracking()
    {
        await using (var context = database.For("items"))
            await new EfRepository<ItemCopy>(context).AddRangeAsync(
            [
                ItemCopy.Create("A", "Alpha", "ألفا", "PCS", true, Tracking.None, "111", true, 1),
                ItemCopy.Create("B", "Beta", "بيتا", "KG", true, Tracking.Serial, "222", true, 1),
                ItemCopy.Create("S", "Service", "خدمة", "HOUR", false, Tracking.None, null, true, 1)
            ], Ct);

        await using var read = database.For("items");
        var repository = new EfRepository<ItemCopy>(read);

        (await repository.ListAsync(new ItemCopiesPageSpec(null, false, 2, 1), Ct)).Select(i => i.Code).ShouldBe(["B"]);
        (await repository.CountAsync(new ItemCopiesPageSpec(null, true, 1, 10), Ct)).ShouldBe(2);
        (await repository.ListAsync(new ItemCopiesPageSpec("222", false, 1, 10), Ct)).Single().Tracking.ShouldBe(Tracking.Serial);
        (await repository.ListAsync(new ItemCopiesPageSpec("ألف", false, 1, 10), Ct)).Select(i => i.Code).ShouldBe(["A"]);
    }
}
