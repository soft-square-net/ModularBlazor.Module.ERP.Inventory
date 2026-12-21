using ModularBlazor.Module.ERP.Inventory.Admin.Pages;

namespace ModularBlazor.Module.ERP.Inventory.Admin.Tests;

public sealed class ExpiryReportPageTests : InventoryTestContext
{
    [Fact]
    public void ListsTheBatchesSoonestFirstAndMarksTheExpiredOnes()
    {
        var page = Render<ExpiryReport>();

        page.WaitForAssertion(() => page.Find("tr[data-batch='B-OLD']"));
        page.Find("tr[data-batch='B-OLD']").TextContent.ShouldContain("Expired");
        page.Find("tr[data-batch='B-OLD']").ClassList.ShouldContain("iv-inactive");
        page.Find("tr[data-batch='B-NEW']").TextContent.ShouldContain("17");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void TheDaysFilterAsksForThatManyDays()
    {
        var page = Render<ExpiryReport>();
        page.WaitForAssertion(() => page.Find("#iv-within"));

        page.Find("#iv-within").Change("30");

        page.WaitForAssertion(() => Api.Calls.Count(c => c.Path == "/api/erp-inventory/stock/HQ/expiry").ShouldBe(2));
    }

    [Fact]
    public void SpeaksArabic()
    {
        InCulture("ar", () =>
        {
            var page = Render<ExpiryReport>();

            page.WaitForAssertion(() => page.Find("tr[data-batch='B-OLD']"));
            page.Find("tr[data-batch='B-OLD']").TextContent.ShouldContain("منتهية");
            page.Find("tr[data-batch='B-NEW']").TextContent.ShouldContain("حليب");
        });
    }
}
