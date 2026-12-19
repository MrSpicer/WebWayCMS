using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Core.Tests;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Users;

namespace WebWayCMS.UserManagement.Tests;

[TestFixture]
public class AdminUserManagementControllerTests
{
    private IUserManagementModel _model = null!;
    private AdminUserManagementController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _model = Substitute.For<IUserManagementModel>();
        _controller = new AdminUserManagementController(_model);
        new MvcHarness().Configure(_controller, ["Admin"]);
    }

    [Test]
    public void Constructor_Null_Throws()
        => Assert.That(() => new AdminUserManagementController(null!), Throws.ArgumentNullException);

    [Test]
    public async Task CreateRole_FlashesTheOutcome_AndReturnsToALocalPage()
    {
        _model.CreateRoleAsync("Author", Arg.Any<UserActor>(), Arg.Any<CancellationToken>())
            .Returns(new UserManagementResult(true, "Created."), new UserManagementResult(false, "Taken."));

        var ok = (LocalRedirectResult)await _controller.CreateRole("Author", null, default);
        var flashed = _controller.TempData["Success"];
        await _controller.CreateRole("Author", null, default);

        Assert.Multiple(() =>
        {
            Assert.That(ok.Url, Is.EqualTo(AdminUserManagementController.DefaultRolesReturnUrl));
            Assert.That(flashed, Is.EqualTo("Created."));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("Taken."));
        });
    }

    [Test]
    public async Task Actor_IsTheSignedInUser()
    {
        _model.DeleteRoleAsync(Arg.Any<string>(), Arg.Any<UserActor>(), Arg.Any<CancellationToken>()).Returns(new UserManagementResult(true, "Deleted."));
        _controller.HttpContext.User = new(new System.Security.Claims.ClaimsIdentity(
            [new(System.Security.Claims.ClaimTypes.NameIdentifier, "u1")], "Test"));

        await _controller.DeleteRole(null, null, default);

        await _model.Received(1).DeleteRoleAsync(string.Empty, Arg.Is<UserActor>(a => a.UserId == "u1"), Arg.Any<CancellationToken>());
    }
}
