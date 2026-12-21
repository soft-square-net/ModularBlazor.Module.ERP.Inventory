using ModularBlazor.Module.ERP.Inventory.Core.ItemAggregate;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.UseCases.Items;
using NSubstitute.ExceptionExtensions;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

public sealed class ItemSyncRules
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ItemChanged Item(string code, int version, string name = "Pen", string tracking = "None") =>
        new(code, name, name, "PCS", true, tracking, null, null, null, true, version);

    [Fact]
    public async Task AddsTheMissingItemsAndBringsOldOnesUpToDate()
    {
        var existing = ItemCopy.Create("OLD", "Old name", "Old name", "PCS", true, Tracking.None, null, true, 1);
        var copies = Substitute.For<IRepository<ItemCopy>>();
        copies.ListAsync(Arg.Any<CancellationToken>()).Returns([existing]);
        List<ItemCopy> added = [];
        copies.AddRangeAsync(Arg.Do<IEnumerable<ItemCopy>>(items => added.AddRange(items)), Arg.Any<CancellationToken>()).Returns(c => c.Arg<IEnumerable<ItemCopy>>());
        var source = Substitute.For<IItemSource>();
        source.ListAllAsync(Arg.Any<CancellationToken>()).Returns([Item("OLD", 2, "New name"), Item("NEW", 1, tracking: "Serial"), Item("ODD", 1, tracking: "Weird")]);

        var result = await new SyncItemsHandler(copies, source).Handle(new SyncItemsCommand(), Ct);

        (result.Value.Added, result.Value.Updated).ShouldBe((2, 1));
        existing.NameEn.ShouldBe("New name");
        added.Select(i => i.Code).ShouldBe(["NEW", "ODD"]);
        added.Select(i => i.Tracking).ShouldBe([Tracking.Serial, Tracking.None]);
    }

    [Fact]
    public async Task AnOldVersionChangesNothingAndSavesNothing()
    {
        var existing = ItemCopy.Create("OLD", "Name", "Name", "PCS", true, Tracking.None, null, true, 5);
        var copies = Substitute.For<IRepository<ItemCopy>>();
        copies.ListAsync(Arg.Any<CancellationToken>()).Returns([existing]);
        var source = Substitute.For<IItemSource>();
        source.ListAllAsync(Arg.Any<CancellationToken>()).Returns([Item("OLD", 3, "Stale")]);

        var result = await new SyncItemsHandler(copies, source).Handle(new SyncItemsCommand(), Ct);

        (result.Value.Added, result.Value.Updated, existing.NameEn).ShouldBe((0, 0, "Name"));
        await copies.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task WhenMasterDataCannotBeReachedItSaysSo()
    {
        var source = Substitute.For<IItemSource>();
        source.ListAllAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new MasterDataUnavailableException("down"));

        var result = await new SyncItemsHandler(Substitute.For<IRepository<ItemCopy>>(), source).Handle(new SyncItemsCommand(), Ct);

        result.Status.ShouldBe(ResultStatus.Unavailable);
    }
}
