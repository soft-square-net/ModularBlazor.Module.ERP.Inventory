using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Items;

/// <param name="Tracking">"None", "Batch" or "Serial".</param>
public sealed record ItemDto(
    string Code, string NameEn, string NameAr, string UnitCode, bool IsStockable, string Tracking, string? Barcode, bool IsActive)
{
    public static ItemDto From(ItemCopy i) => new(i.Code, i.NameEn, i.NameAr, i.UnitCode, i.IsStockable, i.Tracking.ToString(), i.Barcode, i.IsActive);
}

public sealed record ItemPage(IReadOnlyList<ItemDto> Items, int Page, int PageSize, int Total);

public sealed record ListItemsQuery(string? Search, bool StockableOnly, int Page = 1, int PageSize = 20) : IQuery<Result<ItemPage>>;

public sealed class ListItemsHandler(IReadRepository<ItemCopy> items, IOptions<InventoryOptions> options) : IQueryHandler<ListItemsQuery, Result<ItemPage>>
{
    public async ValueTask<Result<ItemPage>> Handle(ListItemsQuery query, CancellationToken ct)
    {
        if (query.Page is < 1 or > 1_000_000 || query.PageSize < 1 || query.PageSize > options.Value.MaxPageSize)
            return Result<ItemPage>.Invalid(new ValidationError("page", $"The page starts at 1 and holds 1 to {options.Value.MaxPageSize} items."));

        var spec = new ItemCopiesPageSpec(query.Search, query.StockableOnly, query.Page, query.PageSize);
        var found = await items.ListAsync(spec, ct);
        return new ItemPage([.. found.Select(ItemDto.From)], query.Page, query.PageSize, await items.CountAsync(spec, ct));
    }
}

/// <summary>This module's copy of what it reads from <c>erp-masterdata.item-changed.v1</c>.</summary>
public sealed record ItemChanged(
    string Code, string NameEn, string NameAr, string UnitCode, bool IsStockable, string Tracking, string? Barcode,
    string? SalesTaxCode, string? PurchaseTaxCode, bool IsActive, int Version);

/// <summary>
/// Keeps an item, new or changed. Unlike a company there is no way to ask for one: an item MasterData made before this
/// module was installed arrives with its next change. The platform saves with the inbox row, so it never saves.
/// </summary>
public sealed class ItemChangedHandler(IRepository<ItemCopy> copies) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var item = envelope.DataAs<ItemChanged>();
        if (await copies.FirstOrDefaultAsync(new ItemCopyByCodeSpec(item.Code), ct) is { } copy)
        {
            copy.Apply(item.NameEn, item.NameAr, item.UnitCode, item.Barcode, item.IsActive, item.Version);
            return;
        }
        var tracking = Enum.TryParse<Tracking>(item.Tracking, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : Tracking.None;
        await copies.AddAsync(ItemCopy.Create(item.Code, item.NameEn, item.NameAr, item.UnitCode, item.IsStockable, tracking, item.Barcode, item.IsActive, item.Version), ct);
    }
}
