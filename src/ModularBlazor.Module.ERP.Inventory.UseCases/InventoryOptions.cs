namespace ModularBlazor.Module.ERP.Inventory.UseCases;

/// <summary>Module settings (section <c>Inventory</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class InventoryOptions
{
    /// <summary>The gateway's address, to ask MasterData about a company this module has not heard of yet.</summary>
    public string ApiBaseUrl { get; set; } = "";

    /// <summary>The most rows a page of the item list returns.</summary>
    public int MaxPageSize { get; set; } = 100;
}
