using soft.square.net.ModularBlazor.Abstractions;

// The Inventory API client as a hidden client module (catalog id "ModularBlazor.Module.ERP.Inventory.Client"): no pages, no menu
// entry; it is loaded when a module that lists it in Dependencies is, and those modules resolve its types from it.
[assembly: ClientModule(Name = "Inventory API client", Hidden = true)]
