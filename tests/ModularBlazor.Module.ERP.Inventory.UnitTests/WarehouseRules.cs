using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.SettingsAggregate;
using ModularBlazor.Module.ERP.Inventory.Core.WarehouseAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Companies;
using ModularBlazor.Module.ERP.Inventory.UseCases.Items;
using ModularBlazor.Module.ERP.Inventory.UseCases.Settings;
using ModularBlazor.Module.ERP.Inventory.UseCases.Warehouses;
using NSubstitute.ExceptionExtensions;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

public sealed class WarehouseRules
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void ANewWarehouseStartsWithAMainLocation()
    {
        var warehouse = Warehouse.Create("hq", "wh-1", "Main store", null);

        (warehouse.CompanyCode, warehouse.Code, warehouse.NameAr).ShouldBe(("HQ", "WH-1", "Main store"));
        warehouse.Locations.Select(l => (l.Code, l.IsActive)).ShouldBe([("MAIN", true)]);
    }

    [Fact]
    public void ACodeIsEnglishLettersDigitsAndHyphens()
    {
        Should.Throw<DomainException>(() => Warehouse.Create("HQ", "مخزن", "Name", null));
        Should.Throw<DomainException>(() => Warehouse.Create("HQ", "A B", "Name", null));
        Should.Throw<DomainException>(() => Warehouse.Create("HQ", new string('A', 21), "Name", null));
        Should.Throw<DomainException>(() => Warehouse.Create("HQ", "W", null, null));
    }

    [Fact]
    public void LocationsHaveUniqueCodesInTheirWarehouse()
    {
        var warehouse = Warehouse.Create("HQ", "W", "Store", null);
        warehouse.AddLocation("a1", "Rack A1", null);

        Should.Throw<DomainException>(() => warehouse.AddLocation("A1", "Again", null));
        Should.Throw<DomainException>(() => warehouse.AddLocation("MAIN", "Again", null));
        warehouse.Locations.Count.ShouldBe(2);
    }

    [Fact]
    public void AWarehouseKeepsAnActiveLocation()
    {
        var warehouse = Warehouse.Create("HQ", "W", "Store", null);
        warehouse.AddLocation("A1", "Rack A1", null);

        warehouse.UpdateLocation("MAIN", "Main", null, isActive: false);
        Should.Throw<DomainException>(() => warehouse.UpdateLocation("A1", "Rack A1", null, isActive: false));
        warehouse.UpdateLocation("MAIN", "Main", null, isActive: true);
        warehouse.UpdateLocation("A1", "Rack A1", null, isActive: false);

        warehouse.Locations.Count(l => l.IsActive).ShouldBe(1);
        Should.Throw<DomainException>(() => warehouse.UpdateLocation("NOPE", "x", null, true));
    }

    [Fact]
    public void EveryChangeIncludingALocationMovesTheVersion()
    {
        var warehouse = Warehouse.Create("HQ", "W", "Store", null);
        warehouse.Update("Store 2", null, true);
        warehouse.AddLocation("A1", "Rack", null);
        warehouse.UpdateLocation("A1", "Rack 1", null, true);

        warehouse.Version.ShouldBe(3);
    }

    [Fact]
    public void NegativeStockIsRefusedUntilAllowed()
    {
        var settings = StockSettings.Create("hq", allowNegativeStock: false);
        settings.AllowNegativeStock.ShouldBeFalse();

        settings.Update(true);

        (settings.CompanyCode, settings.AllowNegativeStock, settings.Version).ShouldBe(("HQ", true, 1));
    }

    [Fact]
    public void ACopyOfAnItemKeepsTheNewestVersionOnly()
    {
        var item = ItemCopy.Create("MILK", "Milk", "لبن", "L", true, Tracking.Batch, null, true, 2);

        item.Apply("Old", "قديم", "KG", null, false, 1);
        item.Name().ShouldBe("Milk");
        item.Apply("Fresh milk", "لبن طازج", "KG", "622", false, 3);

        (item.NameEn, item.UnitCode, item.Barcode, item.IsActive, item.SourceVersion).ShouldBe(("Fresh milk", "KG", "622", false, 3));
        (item.IsStockable, item.Tracking).ShouldBe((true, Tracking.Batch));
    }

    private readonly IRepository<CompanyCopy> _copies = Substitute.For<IRepository<CompanyCopy>>();
    private readonly ICompanyLookup _masterData = Substitute.For<ICompanyLookup>();
    private readonly IRepository<Warehouse> _warehouses = Substitute.For<IRepository<Warehouse>>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();

    private CompanyDirectory Companies()
    {
        _copies.AddAsync(Arg.Any<CompanyCopy>(), Arg.Any<CancellationToken>()).Returns(c => c.Arg<CompanyCopy>());
        return new CompanyDirectory(_copies, _masterData);
    }

    [Fact]
    public async Task AWarehouseNeedsACompanyMasterDataKnows()
    {
        var handler = new CreateWarehouseHandler(_warehouses, Companies(), _events);

        (await handler.Handle(new CreateWarehouseCommand("HQ", "W", "Store", null), Ct)).Status.ShouldBe(ResultStatus.NotFound);

        _masterData.FindAsync("HQ", Arg.Any<CancellationToken>()).ThrowsAsync(new MasterDataUnavailableException("away"));
        (await handler.Handle(new CreateWarehouseCommand("HQ", "W", "Store", null), Ct)).Status.ShouldBe(ResultStatus.Unavailable);
        await _warehouses.DidNotReceive().AddAsync(Arg.Any<Warehouse>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnInactiveCompanyGetsNoWarehouse()
    {
        _masterData.FindAsync("HQ", Arg.Any<CancellationToken>()).Returns(new CompanyInfo("HQ", "Head", "الرئيسي", "EGP", false, 1));

        var result = await new CreateWarehouseHandler(_warehouses, Companies(), _events).Handle(new CreateWarehouseCommand("HQ", "W", "Store", null), Ct);

        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task ACompanyHasOneWarehousePerCode()
    {
        _masterData.FindAsync("HQ", Arg.Any<CancellationToken>()).Returns(new CompanyInfo("HQ", "Head", "الرئيسي", "EGP", true, 1));
        _warehouses.FirstOrDefaultAsync(Arg.Any<WarehouseByCodeSpec>(), Arg.Any<CancellationToken>()).Returns(Warehouse.Create("HQ", "W", "Store", null));
        var handler = new CreateWarehouseHandler(_warehouses, Companies(), _events);

        (await handler.Handle(new CreateWarehouseCommand("HQ", "W", "Again", null), Ct)).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task AWarehouseIsPublishedWithItsLocations()
    {
        _masterData.FindAsync("HQ", Arg.Any<CancellationToken>()).Returns(new CompanyInfo("HQ", "Head", "الرئيسي", "EGP", true, 1));

        var result = await new CreateWarehouseHandler(_warehouses, Companies(), _events).Handle(new CreateWarehouseCommand("hq", "w", "Store", null), Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Locations.Single().Code.ShouldBe("MAIN");
        _events.Received(1).Publish(InventoryEvents.WarehouseChanged, Arg.Is<object>(o => o is WarehouseChanged && ((WarehouseChanged)o).Locations.Count == 1), "warehouse:HQ:W");
    }

    [Fact]
    public async Task ALostRaceOnAWarehouseIsAConflict()
    {
        var warehouse = Warehouse.Create("HQ", "W", "Store", null);
        _warehouses.FirstOrDefaultAsync(Arg.Any<WarehouseByCodeSpec>(), Arg.Any<CancellationToken>()).Returns(warehouse);

        var result = await new AddLocationHandler(_warehouses, _events).Handle(new AddLocationCommand("HQ", "W", 5, "A1", "Rack", null), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        warehouse.Locations.Count.ShouldBe(1);
        await _warehouses.DidNotReceive().UpdateAsync(Arg.Any<Warehouse>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheFirstSaveOfSettingsNeedsVersionZero()
    {
        _masterData.FindAsync("HQ", Arg.Any<CancellationToken>()).Returns(new CompanyInfo("HQ", "Head", "الرئيسي", "EGP", true, 1));
        var settings = Substitute.For<IRepository<StockSettings>>();
        var handler = new UpdateSettingsHandler(settings, Companies(), _events);

        (await handler.Handle(new UpdateSettingsCommand("HQ", 3, true), Ct)).Status.ShouldBe(ResultStatus.Conflict);
        var saved = await handler.Handle(new UpdateSettingsCommand("HQ", 0, true), Ct);

        (saved.IsSuccess, saved.Value.AllowNegativeStock, saved.Value.Version).ShouldBe((true, true, 0));
        await settings.Received(1).AddAsync(Arg.Any<StockSettings>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnItemEventAddsTheItemOnceAndThenUpdatesIt()
    {
        var copies = Substitute.For<IRepository<ItemCopy>>();
        var handler = new ItemChangedHandler(copies);
        var data = new ItemChanged("MILK", "Milk", "لبن", "L", true, "Serial", null, null, null, true, 1);

        await handler.HandleAsync(Envelope(data), Ct);

        await copies.Received(1).AddAsync(Arg.Is<ItemCopy>(c => c.Code == "MILK" && c.Tracking == Tracking.Serial && c.IsStockable), Arg.Any<CancellationToken>());
    }

    private static IntegrationEnvelope Envelope(object data) =>
        new(Guid.NewGuid(), InventoryEvents.ItemChanged, "acme", "item", DateTimeOffset.UnixEpoch, "test", "erp-masterdata",
            System.Text.Json.JsonSerializer.SerializeToElement(data, IntegrationEnvelope.JsonOptions));
}

file static class ItemCopyExtensions
{
    public static string Name(this ItemCopy item) => item.NameEn;
}
