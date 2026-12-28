using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminApiTokensControllerTests
{
    private IApiTokenService _tokens = null!;
    private AdminApiTokensController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _tokens = Substitute.For<IApiTokenService>();
        _controller = new AdminApiTokensController(_tokens);
        new MvcHarness().Configure(_controller, ["Admin"]);
    }

    [Test]
    public void Constructor_Null_Throws() =>
        Assert.That(() => new AdminApiTokensController(null!), Throws.ArgumentNullException);

    [Test]
    public async Task Index_RendersEveryUsersTokens()
    {
        IReadOnlyList<ApiTokenListItem> items = [new(new ApiTokenDTO { Name = "Laptop" }, "a@example.com")];
        _tokens.ListAllAsync(Arg.Any<CancellationToken>()).Returns(items);

        var result = (ViewResult)await _controller.Index(default);

        Assert.Multiple(() =>
        {
            Assert.That(result.ViewName, Does.EndWith("AdminApiTokens/Index.cshtml"));
            Assert.That(result.Model, Is.SameAs(items));
        });
    }

    [Test]
    public async Task Revoke_AsAdmin_FlashesSuccess_AndRedirects()
    {
        var id = Guid.NewGuid();
        _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "admin-1"), new Claim(ClaimTypes.Role, "Admin")], "Test"));
        _tokens.RevokeAsync(id, "admin-1", true, Arg.Any<CancellationToken>()).Returns((true, (string?)null));

        var result = (RedirectToActionResult)await _controller.Revoke(id, default);

        Assert.Multiple(() =>
        {
            Assert.That(result.ActionName, Is.EqualTo(nameof(AdminApiTokensController.Index)));
            Assert.That(_controller.TempData["Success"], Is.EqualTo("The token was revoked."));
        });
    }

    [Test]
    public async Task Revoke_Refused_FlashesTheError()
    {
        _tokens.RevokeAsync(Arg.Any<Guid>(), string.Empty, true, Arg.Any<CancellationToken>()).Returns((false, (string?)"Token not found."));

        await _controller.Revoke(Guid.NewGuid(), default);

        Assert.That(_controller.TempData["Error"], Is.EqualTo("Token not found."));
    }

    [Test]
    public async Task Index_NamesTheSitesTheViewerMaySee()
    {
        var (mine, other) = (new SiteInfo(Guid.NewGuid(), "Mine", true, [], TenantId: Guid.NewGuid()), new SiteInfo(Guid.NewGuid(), "Other", false, []));
        var sites = Substitute.For<ISiteService>();
        sites.ListAsync(Arg.Any<CancellationToken>()).Returns(new List<SiteInfo> { mine, other });
        var grants = Substitute.For<ISiteGrantService>();
        Guid? askedTenant = null;
        grants.VisibleSiteIdsAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<Func<Guid, Guid?>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                askedTenant = call.Arg<Func<Guid, Guid?>>()(mine.Id);
                return new List<Guid> { mine.Id };
            });
        _controller = new AdminApiTokensController(_tokens, sites, grants);
        new MvcHarness().Configure(_controller, ["Admin"]);

        var result = (ViewResult)await _controller.Index(default);

        Assert.That(result.ViewData[AdminApiTokensController.SiteNamesKey], Is.EqualTo(new Dictionary<Guid, string> { [mine.Id] = "Mine" }));
        Assert.That(askedTenant, Is.EqualTo(mine.TenantId));
    }

    [Test]
    public async Task Index_WithoutSiteServices_NamesNone()
    {
        _controller = new AdminApiTokensController(_tokens, Substitute.For<ISiteService>());
        new MvcHarness().Configure(_controller, ["Admin"]);

        var result = (ViewResult)await _controller.Index(default);

        Assert.That(result.ViewData[AdminApiTokensController.SiteNamesKey], Is.Empty);
    }

    // ----- the sites of a token -----

    private static readonly SiteInfo Mine = new(Guid.NewGuid(), "Mine", true, [], TenantId: Guid.NewGuid());
    private static readonly SiteInfo Other = new(Guid.NewGuid(), "Other", false, []);

    private void AsAdminOf(bool system, params SiteInfo[] installed)
    {
        var sites = Substitute.For<ISiteService>();
        sites.ListAsync(Arg.Any<CancellationToken>()).Returns(installed.ToList());
        var grants = Substitute.For<ISiteGrantService>();
        grants.VisibleSiteIdsAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<Func<Guid, Guid?>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Guid>());
        grants.IsSystemAdminAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(system);
        grants.IsSiteAdminAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(call => system || call.ArgAt<Guid>(1) == Mine.Id && call.ArgAt<Guid?>(2) == Mine.TenantId);
        _controller = new AdminApiTokensController(_tokens, sites, grants);
        new MvcHarness().Configure(_controller, ["Admin"]);
        _tokens.SetSitesAsync(Arg.Any<Guid>(), Arg.Any<string>(), true, Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<CancellationToken>())
            .Returns((true, (string?)null));
    }

    private Guid TokenOn(params SiteInfo[] sites)
    {
        var id = Guid.NewGuid();
        _tokens.GetSiteIdsAsync(id, Arg.Any<CancellationToken>()).Returns(sites.Select(s => s.Id).ToList());
        return id;
    }

    private async Task<string?> SetSites(Guid token, params SiteInfo[] sites)
    {
        _controller.TempData.Clear();
        _tokens.ClearReceivedCalls();
        var result = (RedirectToActionResult)await _controller.Sites(token, sites.Select(s => s.Id).ToList(), default);
        Assert.That(result.ActionName, Is.EqualTo(nameof(AdminApiTokensController.Index)));
        var error = _controller.TempData["Error"] as string;
        var saved = _tokens.ReceivedCalls().Any(c => c.GetMethodInfo().Name == nameof(IApiTokenService.SetSitesAsync));
        Assert.That(saved, Is.EqualTo(error == null), "a refusal saves nothing");
        return error;
    }

    [Test]
    public async Task Index_OffersTheSitesTheViewerAdministers_WhenThereAreSeveral()
    {
        async Task<object?> Offered() => ((ViewResult)await _controller.Index(default)).ViewData[AdminApiTokensController.ChoosableSitesKey];

        AsAdminOf(system: false, Mine, Other);
        Assert.That(await Offered(), Is.EqualTo(new[] { Mine }));
        AsAdminOf(system: true, Mine, Other);
        Assert.That(await Offered(), Is.EqualTo(new[] { Mine, Other }));
        AsAdminOf(system: true, Mine);
        Assert.That(await Offered(), Is.Empty, "one site: nothing to choose");
    }

    [Test]
    public async Task Sites_SystemAdmin_SetsAny_OrEverySite()
    {
        AsAdminOf(system: true, Mine, Other);
        var token = TokenOn(Mine);

        Assert.That(await SetSites(token, Other), Is.Null);
        await _tokens.Received(1).SetSitesAsync(token, Arg.Any<string>(), true,
            Arg.Is<IReadOnlyCollection<Guid>?>(s => s!.Single() == Other.Id), Arg.Any<CancellationToken>());
        Assert.That(_controller.TempData["Success"], Is.EqualTo("The token's sites were saved."));
        Assert.That(await SetSites(token), Is.Null);
    }

    [Test]
    public async Task Sites_SiteAdmin_ChangesOnlyTheirOwn_AndNeverWidensToEverySite()
    {
        AsAdminOf(system: false, Mine, Other);

        Assert.That(await SetSites(TokenOn(Other), Other, Mine), Is.Null, "adds their own");
        Assert.That(await SetSites(TokenOn(Other, Mine), Other), Is.Null, "removes their own");
        Assert.That(await SetSites(TokenOn(), Mine), Is.EqualTo("You can only change the sites you administer."), "an unlimited token works on the sites of others");
        Assert.That(await SetSites(TokenOn()), Is.Null, "nothing changes");
        Assert.That(await SetSites(TokenOn(Mine), Mine, Other), Is.EqualTo("You can only change the sites you administer."));
        Assert.That(await SetSites(TokenOn(Mine, Other), Mine), Is.EqualTo("You can only change the sites you administer."));
        Assert.That(await SetSites(TokenOn(Mine)), Is.EqualTo("Only a system Admin can let a token work on every site. Revoke it instead."));
    }

    [Test]
    public async Task Sites_UnknownSite_OrToken_IsRefused()
    {
        AsAdminOf(system: true, Mine, Other);
        Assert.That(await SetSites(TokenOn(Mine), Mine, Other with { Id = Guid.NewGuid() }), Is.EqualTo("You can only change the sites you administer."));

        _tokens.SetSitesAsync(Arg.Any<Guid>(), Arg.Any<string>(), true, Arg.Any<IReadOnlyCollection<Guid>?>(), Arg.Any<CancellationToken>())
            .Returns((false, (string?)"Token not found."));
        await _controller.Sites(Guid.NewGuid(), [Mine.Id], default);
        Assert.That(_controller.TempData["Error"], Is.EqualTo("Token not found."));
    }

    [Test]
    public async Task Sites_WithoutSiteServices_RefusesAnySite()
    {
        Assert.That(await SetSites(TokenOn(), Mine), Is.EqualTo("You can only change the sites you administer."));
    }

    [Test]
    public async Task Sites_SiteAdmin_CannotCutAnUnlimitedTokenOffFromSitesOfOthers()
    {
        AsAdminOf(system: false, Mine, Other);
        Assert.That(await SetSites(TokenOn(), Mine), Is.EqualTo("You can only change the sites you administer."));

        AsAdminOf(system: false, Mine);
        Assert.That(await SetSites(TokenOn(), Mine), Is.Null, "an Admin of every installed site may");
        AsAdminOf(system: true, Mine, Other);
        Assert.That(await SetSites(TokenOn(), Mine), Is.Null, "and so may a system Admin");
    }
}
