using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Core.Tests;

/// <summary>The row menu's and page header's link to an item's Permissions screen.</summary>
[TestFixture]
public class ItemPermissionsLinkTests
{
    private IAdminHandlerRegistry _registry = null!;
    private IPermissionService _permissions = null!;
    private IUrlHelper _url = null!;
    private UrlActionContext? _asked;

    [SetUp]
    public void SetUp()
    {
        _registry = Substitute.For<IAdminHandlerRegistry>();
        var pages = Substitute.For<IAdminCrudHandler>();
        pages.IsContentType.Returns(true);
        var routes = Substitute.For<IAdminCrudHandler>();
        routes.IsContentType.Returns(false);
        _registry.GetHandler("pages").Returns(pages);
        _registry.GetHandler("cmsroutes").Returns(routes);
        _permissions = Substitute.For<IPermissionService>();
        _permissions.IsAllowedAsync(AccountsPermissions.ManageRoles, Arg.Any<CancellationToken>()).Returns(true);
        _url = Substitute.For<IUrlHelper>();
        _asked = null;
        _url.Action(Arg.Do<UrlActionContext>(c => _asked = c)).Returns("/wadmin/pages/permissions/x");
    }

    private DefaultHttpContext Http(bool withServices = true, string? routeType = null)
    {
        var services = new ServiceCollection();
        if (withServices)
            services.AddSingleton(_registry).AddSingleton(_permissions);
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        if (routeType != null)
            http.Request.RouteValues["contentType"] = routeType;
        return http;
    }

    [Test]
    public async Task UrlAsync_LinksAContentTypesItem_ForWhoMayManageRoles()
    {
        var node = Guid.NewGuid();

        var url = await ItemPermissionsLink.UrlAsync(Http(), _url, node, "pages");

        Assert.Multiple(() =>
        {
            Assert.That(url, Is.EqualTo("/wadmin/pages/permissions/x"));
            Assert.That((_asked!.Action, _asked.Controller), Is.EqualTo(("Index", "AdminContentPermissions")));
            var values = new RouteValueDictionary(_asked.Values);
            Assert.That((values["contentType"], values["nodeId"]), Is.EqualTo(("pages", (object)node)));
        });
    }

    [Test]
    public async Task UrlAsync_TakesTheTypeFromTheRoute()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await ItemPermissionsLink.UrlAsync(Http(routeType: "pages"), _url, Guid.NewGuid()), Is.Not.Null);
            Assert.That(await ItemPermissionsLink.UrlAsync(Http(), _url, Guid.NewGuid()), Is.Null, "no type");
        });
    }

    [Test]
    public async Task UrlAsync_NoLink_ForARegistryOrUnknownType_OrWithoutTheRight()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await ItemPermissionsLink.UrlAsync(Http(), _url, Guid.NewGuid(), "cmsroutes"), Is.Null);
            Assert.That(await ItemPermissionsLink.UrlAsync(Http(), _url, Guid.NewGuid(), "ghosts"), Is.Null);
            Assert.That(await ItemPermissionsLink.UrlAsync(Http(withServices: false), _url, Guid.NewGuid(), "pages"), Is.Null);
        });
        _permissions.IsAllowedAsync(AccountsPermissions.ManageRoles, Arg.Any<CancellationToken>()).Returns(false);
        Assert.That(await ItemPermissionsLink.UrlAsync(Http(), _url, Guid.NewGuid(), "pages"), Is.Null);
    }

    [Test]
    public async Task MayManageRolesAsync_AsksOncePerRequest()
    {
        var http = Http();

        Assert.That(await ItemPermissionsLink.MayManageRolesAsync(http), Is.True);
        Assert.That(await ItemPermissionsLink.MayManageRolesAsync(http), Is.True);
        await _permissions.Received(1).IsAllowedAsync(AccountsPermissions.ManageRoles, Arg.Any<CancellationToken>());
        Assert.That(await ItemPermissionsLink.MayManageRolesAsync(Http(withServices: false)), Is.False);
    }

    [Test]
    public void NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => ItemPermissionsLink.UrlAsync(null!, _url, Guid.NewGuid()), Throws.ArgumentNullException);
            Assert.That(() => ItemPermissionsLink.UrlAsync(Http(), null!, Guid.NewGuid()), Throws.ArgumentNullException);
            Assert.That(() => ItemPermissionsLink.MayManageRolesAsync(null!), Throws.ArgumentNullException);
        });
    }
}
