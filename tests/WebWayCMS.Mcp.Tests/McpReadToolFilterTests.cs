using Microsoft.Extensions.DependencyInjection;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Mcp.Tests;

/// <summary>A read-only tool's call runs inside the read filter; any other call does not.</summary>
[TestFixture]
public class McpReadToolFilterTests
{
    private IContentPermissionFilters _filters = null!;
    private bool _active;

    [SetUp]
    public void SetUp()
    {
        _active = false;
        _filters = Substitute.For<IContentPermissionFilters>();
        _filters.Use().Returns(_ =>
        {
            _active = true;
            return Substitute.For<IDisposable>();
        });
    }

    private async Task<bool> FilteredAsync(bool? readOnly, bool withFilters = true, bool withServices = true)
    {
        _active = false;
        var tool = McpServerTool.Create(() => "ok", new McpServerToolCreateOptions { Name = "t", ReadOnly = readOnly });
        var services = new ServiceCollection();
        if (withFilters)
            services.AddSingleton(_filters);
        var context = new RequestContext<CallToolRequestParams>(Substitute.For<McpServer>(), new JsonRpcRequest { Method = "tools/call" })
        {
            MatchedPrimitive = tool,
            Services = withServices ? services.BuildServiceProvider() : null,
        };
        var filteredDuring = false;
        var handler = McpReadToolFilter.Apply((_, _) =>
        {
            filteredDuring = _active;
            return ValueTask.FromResult(new CallToolResult());
        });

        await handler(context, CancellationToken.None);
        return filteredDuring;
    }

    [Test]
    public async Task Apply_FiltersOnlyReadOnlyTools_WhenTheFiltersAreRegistered()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await FilteredAsync(true), Is.True);
            Assert.That(await FilteredAsync(false), Is.False);
            Assert.That(await FilteredAsync(null), Is.False);
            Assert.That(await FilteredAsync(true, withFilters: false), Is.False);
            Assert.That(await FilteredAsync(true, withServices: false), Is.False);
            Assert.That(() => McpReadToolFilter.Apply(null!), Throws.ArgumentNullException);
        });
    }
}
