using ModularBlazor.Module.ERP.Inventory.Admin.Pages;

namespace ModularBlazor.Module.ERP.Inventory.Admin.Tests;

public sealed class StockValuePageTests : InventoryTestContext
{
    [Fact]
    public void ShowsEachItemAtEachPlaceWithTheTotalsPerWarehouseAndOverall()
    {
        var page = Render<StockValue>();

        page.WaitForAssertion(() => page.Find("tr[data-item='PEN']"));
        page.Find("tr[data-item='INK']").TextContent.ShouldContain("L1");
        page.Find("tr[data-warehouse='W1']").TextContent.ShouldContain("30.00");
        page.Find("#iv-total").TextContent.ShouldContain("38.00");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ChangingTheDateAsksAgain()
    {
        var page = Render<StockValue>();
        page.WaitForAssertion(() => page.Find("#iv-asof"));

        page.Find("#iv-asof").Change("2027-03-01");

        page.WaitForAssertion(() => Api.Calls.Count(c => c.Path == "/api/erp-inventory/reports/stock-value/HQ").ShouldBe(2));
    }

    [Fact]
    public void ExportOffersTheWorkbookAsADownload()
    {
        var page = Render<StockValue>();
        page.WaitForAssertion(() => page.Find("tr[data-item='PEN']"));

        page.Find("#iv-export").Click();

        page.WaitForAssertion(() => page.Find("#iv-download").GetAttribute("download").ShouldBe("stock-value-HQ-20270315.xlsx"));
    }

    [Fact]
    public void SpeaksArabic()
    {
        InCulture("ar", () =>
        {
            var page = Render<StockValue>();

            page.WaitForAssertion(() => page.Find("tr[data-item='PEN']"));
            page.Find("tr[data-item='PEN']").TextContent.ShouldContain("قلم");
        });
    }
}
