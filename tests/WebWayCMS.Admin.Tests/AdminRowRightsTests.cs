using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Core.Tests;

/// <summary>Whether a list row offers an action: the user's permission on the row's item.</summary>
[TestFixture]
public class AdminRowRightsTests
{
    [Test]
    public async Task AllowsAsync_AsksTheFilters_ForANodeIdsRow()
    {
        var allowed = Guid.NewGuid();
        var filters = Substitute.For<IContentPermissionFilters>();
        filters.AllowsAsync("pages", ContentPermissions.Delete, allowed, Arg.Any<CancellationToken>()).Returns(true);
        var services = new ServiceCollection().AddSingleton(filters).BuildServiceProvider();

        Assert.Multiple(async () =>
        {
            Assert.That(await AdminRowRights.AllowsAsync(services, "pages", ContentPermissions.Delete, allowed.ToString()), Is.True);
            Assert.That(await AdminRowRights.AllowsAsync(services, "pages", ContentPermissions.Delete, Guid.NewGuid().ToString()), Is.False);
            Assert.That(await AdminRowRights.AllowsAsync(services, "pages", ContentPermissions.Delete, "a-key"), Is.True, "not a node id");
        });
    }

    [Test]
    public async Task AllowsAsync_WithoutFilters_Offers()
    {
        var services = new ServiceCollection().BuildServiceProvider();

        Assert.That(await AdminRowRights.AllowsAsync(services, "pages", ContentPermissions.Delete, Guid.NewGuid().ToString()), Is.True);
        Assert.That(() => AdminRowRights.AllowsAsync(null!, "pages", ContentPermissions.Delete, "x"), Throws.ArgumentNullException);
    }
}
