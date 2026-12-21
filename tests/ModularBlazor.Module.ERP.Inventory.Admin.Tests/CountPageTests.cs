using soft.square.net.ModularBlazor.Abstractions.MudTail;
using ModularBlazor.Module.ERP.Inventory.Admin.Pages;

namespace ModularBlazor.Module.ERP.Inventory.Admin.Tests;

public sealed class StockCountPageTests : InventoryTestContext
{
    [Fact]
    public void ListsTheCountsAndOffersToStartOne()
    {
        var page = Render<StockCounts>();

        page.WaitForAssertion(() => page.Find("tr[data-count-row='5']"));
        page.Find("tr[data-count-row='6']").TextContent.ShouldContain("Review");
        page.Find("tr[data-count-row='6']").TextContent.ShouldContain("1 / 1");
        page.Find("#iv-start-count");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ACountBeingCountedCanBeSavedAndClosedAndShowsNoQuantitiesFromTheSystem()
    {
        var page = Render<StockCounts>();
        page.WaitForAssertion(() => page.Find("tr[data-count-row='5'] .iv-open-count"));

        page.Find("tr[data-count-row='5'] .iv-open-count").Click();

        page.WaitForAssertion(() => page.Find("#iv-close-count"));
        page.Find("#iv-save-count");
        page.FindAll("#iv-approve-count").ShouldBeEmpty();
        page.FindComponent<MudTailLinesGrid>().Instance.Columns.Select(c => c.Key).ShouldNotContain("expected"); // the counters do not see the system's quantities
    }

    [Fact]
    public void AClosedCountShowsItsDifferencesAndIsApprovedByPressingTwice()
    {
        var page = Render<StockCounts>();
        page.WaitForAssertion(() => page.Find("tr[data-count-row='6'] .iv-open-count"));
        page.Find("tr[data-count-row='6'] .iv-open-count").Click();

        page.WaitForAssertion(() => page.Find("#iv-approve-count"));
        page.FindComponent<MudTailLinesGrid>().Instance.Columns.Select(c => c.Key).ShouldBe(["item", "location", "lot", "expiry", "expected", "counted", "difference"]);
        page.FindAll("#iv-close-count").ShouldBeEmpty();
        page.Find("#iv-reopen-count");

        page.Find("#iv-approve-count").Click();
        Api.Calls.ShouldNotContain(("POST", "/api/erp-inventory/counts/HQ/6/approve"));
        page.Find("#iv-approve-count").TextContent.ShouldContain("Press again");
        page.Find("#iv-approve-count").Click();

        page.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/erp-inventory/counts/HQ/6/approve")));
        page.WaitForAssertion(() => page.Find("#iv-count-status").TextContent.ShouldContain("Approved"));
        page.FindAll("#iv-approve-count").ShouldBeEmpty();
        page.Markup.ShouldContain("ADJ-2027-000001");
    }

    [Fact]
    public void SpeaksArabic()
    {
        InCulture("ar", () =>
        {
            var page = Render<StockCounts>();

            page.WaitForAssertion(() => page.Find("#iv-start-count"));
            page.Find("#iv-start-count").TextContent.ShouldContain("ابدأ الجرد");
        });
    }
}
