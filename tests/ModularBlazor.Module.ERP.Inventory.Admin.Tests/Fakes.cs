using System.Net;
using System.Text;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Share.All.Localization;

namespace ModularBlazor.Module.ERP.Inventory.Admin.Tests;

/// <summary>What every component test registers: the module's texts through the platform's own localizer, a fake API.</summary>
public abstract class InventoryTestContext : BunitContext
{
    protected FakeApi Api { get; } = new();

    protected InventoryTestContext()
    {
        // The host's localizer: each assembly's embedded i18n/{culture}.json, keys are the English texts.
        Services.AddSingleton<IStringLocalizerFactory>(new EmbeddedJsonStringLocalizerFactory());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(Api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
    }

    /// <summary>Runs <paramref name="test"/> with the UI in <paramref name="culture"/>, as a user who chose that language.</summary>
    protected static void InCulture(string culture, Action test)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            test();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}

/// <summary>The module's API, answered from memory; every call is recorded.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    public List<(string Method, string Path)> Calls { get; } = [];

    public Dictionary<string, string> Answers { get; } = new()
    {
        ["/api/erp-masterdata/companies"] = """
            [ { "code": "HQ", "nameEn": "Nile Press", "nameAr": "دار النيل" } ]
            """,
        ["/api/erp-inventory/warehouses/HQ"] = """
            [ { "companyCode": "HQ", "code": "MAIN", "nameEn": "Main store", "nameAr": "المخزن الرئيسي", "isActive": true, "version": 2,
                "locations": [ { "code": "MAIN", "nameEn": "Main", "nameAr": "الرئيسي", "isActive": true },
                               { "code": "A1", "nameEn": "Rack A1", "nameAr": "رف أ1", "isActive": true } ] } ]
            """,
        ["/api/erp-inventory/settings/HQ"] = """{ "companyCode": "HQ", "allowNegativeStock": false, "version": 0 }""",
        ["/api/erp-inventory/items"] = """
            { "page": 1, "pageSize": 100, "total": 2, "items": [
              { "code": "PEN", "nameEn": "Pen", "nameAr": "قلم", "unitCode": "PCS", "isStockable": true, "tracking": "None", "isActive": true },
              { "code": "SN1", "nameEn": "Laptop", "nameAr": "حاسوب", "unitCode": "PCS", "isStockable": true, "tracking": "Serial", "isActive": true } ] }
            """,
        ["/api/erp-inventory/orders/HQ"] = """
            [ { "number": "PO-2027-000001", "revision": 0, "status": "Approved", "supplierCode": "SUP", "currency": "EGP" } ]
            """,
        ["/api/erp-inventory/orders/HQ/PO-2027-000001"] = """
            { "number": "PO-2027-000001", "revision": 0, "status": "Approved", "supplierCode": "SUP", "currency": "EGP", "tolerancePercent": 0,
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "quantity": 10, "unitPrice": 5, "receivedQuantity": 4, "remaining": 6 } ] }
            """,
        ["/api/erp-inventory/sales-orders/HQ"] = """
            [ { "number": "SO-2027-000001", "revision": 0, "status": "Approved", "customerCode": "CUS" } ]
            """,
        ["/api/erp-inventory/sales-orders/HQ/SO-2027-000001"] = """
            { "number": "SO-2027-000001", "revision": 0, "status": "Approved", "customerCode": "CUS",
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "quantity": 6, "deliveredQuantity": 2, "remaining": 4 } ] }
            """,
        ["/api/erp-inventory/items/sync"] = """{ "added": 2, "updated": 1 }""",
        ["/api/erp-inventory/documents/HQ"] = """
            { "total": 2, "items": [
              { "id": 7, "kind": "Receipt", "status": "Posted", "number": "RCV-2027-000001", "date": "2027-03-15", "warehouseCode": "MAIN", "lineCount": 1 },
              { "id": 8, "kind": "Issue", "status": "Draft", "number": null, "date": "2027-03-20", "warehouseCode": "MAIN", "lineCount": 1 } ] }
            """,
        ["/api/erp-inventory/documents/HQ/7"] = """
            { "id": 7, "kind": "Receipt", "status": "Posted", "number": "RCV-2027-000001", "date": "2027-03-15", "warehouseCode": "MAIN", "version": 2,
              "ledgerStatus": "Rejected", "ledgerCode": "period-closed", "ledgerReason": "The period is closed.",
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "locationCode": "MAIN", "quantity": 10, "unitCost": 5, "value": 50 } ] }
            """,
        ["/api/erp-inventory/documents/HQ/7/ledger"] = """
            { "id": 7, "kind": "Receipt", "status": "Posted", "number": "RCV-2027-000001", "date": "2027-03-15", "warehouseCode": "MAIN", "version": 2,
              "ledgerStatus": "Pending", "lines": [ { "lineNumber": 1, "itemCode": "PEN", "locationCode": "MAIN", "quantity": 10, "unitCost": 5, "value": 50 } ] }
            """,
        ["/api/erp-inventory/documents/HQ/8"] = """
            { "id": 8, "kind": "Issue", "status": "Draft", "date": "2027-03-20", "warehouseCode": "MAIN", "version": 1,
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "locationCode": "A1", "quantity": 2 } ] }
            """,
        ["/api/erp-inventory/stock/HQ"] = """
            { "total": 1, "items": [ { "itemCode": "PEN", "itemNameEn": "Pen", "itemNameAr": "قلم", "unitCode": "PCS", "warehouseCode": "MAIN",
                                       "quantity": 12, "averageCost": 5.5, "value": 66 } ] }
            """,
        ["/api/erp-inventory/stock/HQ/MAIN/PEN/locations"] = """[ { "locationCode": "MAIN", "quantity": 8 }, { "locationCode": "A1", "quantity": 4 } ]""",
        ["/api/erp-inventory/counts/HQ"] = """
            { "total": 2, "items": [
              { "id": 5, "number": "CNT-2027-000001", "status": "Counting", "warehouseCode": "MAIN", "startedAt": "2027-03-01T08:00:00+00:00", "lineCount": 2, "countedLines": 0 },
              { "id": 6, "number": "CNT-2027-000002", "status": "Review", "warehouseCode": "MAIN", "locationCode": "A1", "startedAt": "2027-03-02T08:00:00+00:00", "lineCount": 1, "countedLines": 1 } ] }
            """,
        ["/api/erp-inventory/counts/HQ/5"] = """
            { "id": 5, "number": "CNT-2027-000001", "status": "Counting", "warehouseCode": "MAIN", "startedAt": "2027-03-01T08:00:00+00:00", "version": 1,
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "locationCode": "MAIN", "added": false },
                         { "lineNumber": 2, "itemCode": "SN1", "locationCode": "MAIN", "lot": "S1", "added": false } ] }
            """,
        ["/api/erp-inventory/counts/HQ/6"] = """
            { "id": 6, "number": "CNT-2027-000002", "status": "Review", "warehouseCode": "MAIN", "locationCode": "A1", "startedAt": "2027-03-02T08:00:00+00:00", "version": 3,
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "locationCode": "A1", "expected": 4, "counted": 3, "difference": -1, "added": false } ] }
            """,
        ["/api/erp-inventory/counts/HQ/6/approve"] = """
            { "id": 6, "number": "CNT-2027-000002", "status": "Approved", "warehouseCode": "MAIN", "locationCode": "A1", "startedAt": "2027-03-02T08:00:00+00:00", "version": 4,
              "adjustmentNumber": "ADJ-2027-000001",
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "locationCode": "A1", "expected": 4, "counted": 3, "difference": -1, "added": false } ] }
            """,
        ["/api/erp-inventory/reports/stock-value/HQ"] = """
            { "companyCode": "HQ", "asOf": "2027-03-15", "currency": "EGP", "totalValue": 38, "receivedValue": 0,
              "lines": [
                { "itemCode": "PEN", "itemNameEn": "Pen", "itemNameAr": "قلم", "unitCode": "PCS", "warehouseCode": "W1", "locationCode": "A1", "quantity": 6, "averageCost": 5, "value": 30 },
                { "itemCode": "INK", "itemNameEn": "Ink", "itemNameAr": "حبر", "unitCode": "PCS", "warehouseCode": "W2", "locationCode": "MAIN", "lot": "L1", "quantity": 4, "averageCost": 2, "value": 8 } ],
              "warehouses": [ { "warehouseCode": "W1", "value": 30 }, { "warehouseCode": "W2", "value": 8 } ] }
            """,
        ["/api/erp-inventory/reports/stock-value/HQ/export"] = """{ "fileName": "stock-value-HQ-20270315.xlsx", "content": "AAEC" }""",
        ["/api/erp-inventory/stock/HQ/expiry"] = """
            { "total": 2, "items": [
              { "itemCode": "MLK", "itemNameEn": "Milk", "itemNameAr": "حليب", "warehouseCode": "MAIN", "locationCode": "MAIN", "batch": "B-OLD",
                "expiry": "2027-03-10", "quantity": 4, "daysLeft": -5 },
              { "itemCode": "MLK", "itemNameEn": "Milk", "itemNameAr": "حليب", "warehouseCode": "MAIN", "locationCode": "A1", "batch": "B-NEW",
                "expiry": "2027-04-01", "quantity": 10, "daysLeft": 17 } ] }
            """,
        ["/api/erp-inventory/stock/HQ/moves"] = """
            { "total": 1, "items": [ { "id": 1, "date": "2027-03-15", "kind": "Receipt", "documentNumber": "RCV-2027-000001", "documentId": 7, "lineNumber": 1,
                                       "itemCode": "PEN", "warehouseCode": "MAIN", "locationCode": "MAIN", "quantity": 10, "unitCost": 5, "value": 50 } ] }
            """,
    };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath.TrimEnd('/');
        Calls.Add((request.Method.Method, path));
        return Task.FromResult(Answers.TryGetValue(path, out var json)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
