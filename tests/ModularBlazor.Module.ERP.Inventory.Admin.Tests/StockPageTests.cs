using ModularBlazor.Module.ERP.Inventory.Admin.Pages;

namespace ModularBlazor.Module.ERP.Inventory.Admin.Tests;

public sealed class StockDocumentPageTests : InventoryTestContext
{
    [Fact]
    public void ListsTheDocumentsAndReadsTheStockedItemsForTheGrid()
    {
        var page = Render<StockDocuments>();

        page.WaitForAssertion(() => page.Find("tr[data-document='7']"));
        page.Markup.ShouldContain("RCV-2027-000001");
        page.Find("tr[data-document='8']").TextContent.ShouldContain("Draft Issue");
        Api.Calls.Select(c => c.Path).ShouldContain("/api/erp-inventory/items");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ANewReceiptOpensTheGridWithSaveAndPostOnlyAfterSaving()
    {
        var page = Render<StockDocuments>();
        page.WaitForAssertion(() => page.Find("#iv-new-receipt"));

        page.Find("#iv-new-receipt").Click();

        page.Find("#iv-warehouse");
        page.Find("#iv-save");
        page.FindAll("#iv-post").ShouldBeEmpty();
        page.FindAll("#iv-reverse").ShouldBeEmpty();
        page.FindAll("#iv-to-warehouse").ShouldBeEmpty();
    }

    [Fact]
    public void AReceiptCanBeAgainstAnOrderAndTakesItsLinesWithWhatIsLeft()
    {
        var page = Render<StockDocuments>();
        page.WaitForAssertion(() => page.Find("#iv-new-receipt"));
        page.Find("#iv-new-receipt").Click();
        page.WaitForAssertion(() => page.Find("#iv-order"));
        page.Find("#iv-order").InnerHtml.ShouldContain("PO-2027-000001");

        page.Find("#iv-order").Change("PO-2027-000001");

        page.WaitForAssertion(() => page.Find("#iv-order-note"));
        Api.Calls.ShouldContain(("GET", "/api/erp-inventory/orders/HQ/PO-2027-000001"));
    }

    [Fact]
    public void AnIssueCanBeADeliveryAgainstASalesOrderAndTakesWhatIsLeftToDeliver()
    {
        var page = Render<StockDocuments>();
        page.WaitForAssertion(() => page.Find("#iv-new-issue"));
        page.Find("#iv-new-issue").Click();
        page.WaitForAssertion(() => page.Find("#iv-order"));
        page.Find("#iv-order").InnerHtml.ShouldContain("SO-2027-000001");
        page.Markup.ShouldContain("Against sales order");

        page.Find("#iv-order").Change("SO-2027-000001");

        page.WaitForAssertion(() => page.Find("#iv-order-note").TextContent.ShouldContain("left to deliver"));
        Api.Calls.ShouldContain(("GET", "/api/erp-inventory/sales-orders/HQ/SO-2027-000001"));
    }

    [Fact]
    public void OnlyAReceiptOrAnIssueOffersOrders()
    {
        var page = Render<StockDocuments>();
        page.WaitForAssertion(() => page.Find("#iv-new-adjustment"));

        page.Find("#iv-new-adjustment").Click();

        page.Find("#iv-warehouse");
        page.FindAll("#iv-order").ShouldBeEmpty();
    }

    [Fact]
    public void ATransferNamesTheWarehouseItGoesTo()
    {
        var page = Render<StockDocuments>();
        page.WaitForAssertion(() => page.Find("#iv-new-transfer"));

        page.Find("#iv-new-transfer").Click();

        page.Find("#iv-to-warehouse");
    }

    [Fact]
    public void ARefusedDocumentShowsFinancesReasonAndCanBeSentAgain()
    {
        var page = Render<StockDocuments>();
        page.WaitForAssertion(() => page.Find("tr[data-document='7'] .iv-open-document"));

        page.Find("tr[data-document='7'] .iv-open-document").Click();

        page.WaitForAssertion(() => page.Find("#iv-ledger-retry"));
        page.Find("#iv-ledger").TextContent.ShouldContain("The period is closed.");
        page.Find("#iv-ledger").GetAttribute("data-ledger").ShouldBe("Rejected");

        page.Find("#iv-ledger-retry").Click();

        page.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/erp-inventory/documents/HQ/7/ledger")));
        page.WaitForAssertion(() => page.FindAll("#iv-ledger-retry").ShouldBeEmpty());
        page.Find("#iv-ledger").GetAttribute("data-ledger").ShouldBe("Pending");
    }

    [Fact]
    public void ADraftCanBePostedOrRemovedAndAPostedOneOnlyReversed()
    {
        var page = Render<StockDocuments>();
        page.WaitForAssertion(() => page.Find("tr[data-document='8'] .iv-open-document"));

        page.Find("tr[data-document='8'] .iv-open-document").Click();
        page.WaitForAssertion(() => page.Find("#iv-post"));
        page.Find("#iv-delete");
        page.FindAll("#iv-reverse").ShouldBeEmpty();

        page.Find("tr[data-document='7'] .iv-open-document").Click();
        page.WaitForAssertion(() => page.Find("#iv-reverse"));
        page.FindAll("#iv-save").ShouldBeEmpty();
        page.FindAll("#iv-post").ShouldBeEmpty();
        page.FindAll("#iv-delete").ShouldBeEmpty();
    }

    [Fact]
    public void SpeaksArabic()
    {
        InCulture("ar", () =>
        {
            var page = Render<StockDocuments>();

            page.WaitForAssertion(() => page.Find("#iv-new-receipt"));
            page.Find("#iv-new-receipt").TextContent.ShouldContain("استلام جديد");
            page.Find("#iv-new-transfer").TextContent.ShouldContain("تحويل جديد");
        });
    }
}

public sealed class StockOnHandPageTests : InventoryTestContext
{
    [Fact]
    public void ShowsTheLevelsWithQuantityAverageCostAndValue()
    {
        var page = Render<StockOnHand>();

        page.WaitForAssertion(() => page.Find("tr[data-item='PEN']"));
        var row = page.Find("tr[data-item='PEN']").TextContent;
        row.ShouldContain("12");
        row.ShouldContain("5.5");
        row.ShouldContain("66.00");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void WhereShowsTheLocationsOfAnItem()
    {
        var page = Render<StockOnHand>();
        page.WaitForAssertion(() => page.Find("tr[data-item='PEN'] .iv-where"));

        page.Find("tr[data-item='PEN'] .iv-where").Click();

        page.WaitForAssertion(() => page.Find(".iv-locations").TextContent.ShouldContain("A1"));
        page.Find(".iv-locations").TextContent.ShouldContain("8");
    }

    [Fact]
    public void MovesListsTheHistoryOfAnItem()
    {
        var page = Render<StockOnHand>();
        page.WaitForAssertion(() => page.Find("tr[data-item='PEN'] .iv-moves"));

        page.Find("tr[data-item='PEN'] .iv-moves").Click();

        page.WaitForAssertion(() => page.Find(".iv-moves-table").TextContent.ShouldContain("RCV-2027-000001"));
        Api.Calls.ShouldContain(("GET", "/api/erp-inventory/stock/HQ/moves"));
    }

    [Fact]
    public void TheSyncButtonAsksTheServerToBringInTheItems()
    {
        var page = Render<StockOnHand>();
        page.WaitForAssertion(() => page.Find("#iv-sync"));

        page.Find("#iv-sync").Click();

        page.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/erp-inventory/items/sync")));
    }

    [Fact]
    public void SpeaksArabic()
    {
        InCulture("ar", () =>
        {
            var page = Render<StockOnHand>();

            page.WaitForAssertion(() => page.Find("#iv-sync"));
            page.Find("#iv-sync").TextContent.ShouldContain("جلب الأصناف");
            page.Find("tr[data-item='PEN']").TextContent.ShouldContain("قلم");
        });
    }
}
