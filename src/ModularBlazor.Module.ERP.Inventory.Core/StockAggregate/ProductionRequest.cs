namespace ModularBlazor.Module.ERP.Inventory.Core.StockAggregate;

/// <summary>
/// A request from Manufacturing to move stock for a work order (issue its materials or receive its finished goods), and what became of
/// it. It is kept so that the same request sent again (events are delivered at least once) is answered again and never posted twice.
/// A refused request leaves no stock document.
/// </summary>
public sealed class ProductionRequest : AggregateRoot<int>, ITenantOwned
{
    public const int RequestIdMaxLength = 80;
    public const int ReasonMaxLength = 500;

    private ProductionRequest() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";

    /// <summary>The caller's own id of the request, for example <c>WO-2027-000001:3</c>. Unique per company.</summary>
    public string RequestId { get; private set; } = "";

    public string OrderNumber { get; private set; } = "";

    /// <summary>"issue" or "receipt".</summary>
    public string Kind { get; private set; } = "";

    public bool IsPosted { get; private set; }

    /// <summary>The stock document written (null when the request was refused).</summary>
    public string? DocumentNumber { get; private set; }

    public string? Reason { get; private set; }

    /// <summary>The answer that was published, as JSON, so that a repeated request gets the same one.</summary>
    public string Answer { get; private set; } = "";

    public DateTimeOffset At { get; private set; }

    public static ProductionRequest Posted(string company, string requestId, string order, string kind, string document, string answer, DateTimeOffset at) =>
        new() { CompanyCode = company, RequestId = requestId, OrderNumber = order, Kind = kind, IsPosted = true, DocumentNumber = document, Answer = answer, At = at };

    public static ProductionRequest Refused(string company, string requestId, string order, string kind, string reason, string answer, DateTimeOffset at) =>
        new() { CompanyCode = company, RequestId = requestId, OrderNumber = order, Kind = kind, IsPosted = false, Reason = reason.Length > ReasonMaxLength ? reason[..ReasonMaxLength] : reason, Answer = answer, At = at };
}

public sealed class ProductionRequestSpec : SingleResultSpecification<ProductionRequest>
{
    public ProductionRequestSpec(string companyCode, string requestId) => Query.Where(r => r.CompanyCode == companyCode && r.RequestId == requestId);
}
