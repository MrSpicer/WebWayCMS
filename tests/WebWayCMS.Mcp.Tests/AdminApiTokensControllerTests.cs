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
}
