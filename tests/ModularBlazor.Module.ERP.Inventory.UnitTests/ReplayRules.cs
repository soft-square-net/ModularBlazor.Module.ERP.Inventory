using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using ModularBlazor.Module.ERP.Inventory.UseCases;
using ModularBlazor.Module.ERP.Inventory.Web.Endpoints;

namespace ModularBlazor.Module.ERP.Inventory.UnitTests;

public sealed class ReplayRules
{
    [Fact]
    public void ReplayHasItsOwnPermissionThatAnImpersonatorDoesNotGet()
    {
        var replay = InventoryPermissions.All.Single(p => p.Name == "erp-inventory.replay");
        replay.BlockedWhileActing.ShouldBeTrue();
        InventoryPermissions.Replay.ShouldBe("erp-inventory.replay");
    }

    [Fact]
    public void TheReplayEndpointAsksForThatPermissionOnly()
    {
        var builder = WebApplication.CreateBuilder();
        var app = builder.Build();
        ReplayEndpoints.Map(app.MapGroup("/replay"));

        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>().Single();

        endpoint.RoutePattern.RawText.ShouldBe("/replay/{company}");
        endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.ShouldBe(["POST"]);
        var policy = endpoint.Metadata.GetMetadata<AuthorizationPolicy>().ShouldNotBeNull();
        policy.Requirements.OfType<PermissionRequirement>().Single().AnyOf.ShouldBe([InventoryPermissions.Replay]);
    }
}
