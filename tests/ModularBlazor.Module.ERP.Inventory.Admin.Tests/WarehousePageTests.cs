using ModularBlazor.Module.ERP.Inventory.Admin.Pages;

namespace ModularBlazor.Module.ERP.Inventory.Admin.Tests;

public sealed class WarehousePageTests : InventoryTestContext
{
    [Fact]
    public void AsksForTheCompaniesThenTheWarehousesAndSettings()
    {
        var page = Render<Warehouses>();

        page.WaitForAssertion(() => Api.Calls.Select(c => c.Path).ShouldBe(
            ["/api/erp-masterdata/companies", "/api/erp-inventory/warehouses/HQ", "/api/erp-inventory/settings/HQ"]));
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsEachWarehouseWithItsLocations()
    {
        var page = Render<Warehouses>();

        page.WaitForAssertion(() => page.Find("[data-warehouse=MAIN]"));
        page.FindAll("[data-warehouse=MAIN] [data-location]").Select(r => r.GetAttribute("data-location")).ShouldBe(["MAIN", "A1"]);
        page.Markup.ShouldContain("Main store");
    }

    [Fact]
    public void SettingsStartWithNegativeStockRefused()
    {
        var page = Render<Warehouses>();

        page.WaitForAssertion(() => page.Find("#iv-negative"));
        page.Find("#iv-negative").HasAttribute("checked").ShouldBeFalse();
    }

    [Fact]
    public void SavingTheSettingsSendsTheChoiceWithTheVersion()
    {
        var page = Render<Warehouses>();
        page.WaitForAssertion(() => page.Find("#iv-negative"));
        page.Find("#iv-negative").Change(true);

        page.Find("#iv-save-settings").Click();

        page.WaitForAssertion(() => Api.Calls.ShouldContain(("PUT", "/api/erp-inventory/settings/HQ")));
    }

    [Fact]
    public void ANewWarehouseTakesACodeAndNames()
    {
        var page = Render<Warehouses>();
        page.WaitForAssertion(() => page.Find("#iv-new"));

        page.Find("#iv-new").Click();

        page.Find("#iv-code");
        page.Find("#iv-name-en");
        page.Find("#iv-name-ar");
        page.FindAll("#iv-active").ShouldBeEmpty();
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        var page = Render<Warehouses>();

        page.WaitForAssertion(() => page.Find("[data-warehouse=MAIN]"));
        page.Markup.ShouldContain("الشركة");
        page.Markup.ShouldContain("إعدادات المخزون");
        page.FindAll("button").Any(b => b.TextContent.Trim() == "مستودع جديد").ShouldBeTrue();
    });
}
