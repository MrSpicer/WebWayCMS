using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Core.Tests;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Users;

namespace WebWayCMS.UserManagement.Tests;

[TestFixture]
public class AdminUserManagementExportTests
{
    private IUserManagementModel _model = null!;
    private IPersonalDataService _personal = null!;

    [SetUp]
    public void SetUp()
    {
        _model = Substitute.For<IUserManagementModel>();
        _personal = Substitute.For<IPersonalDataService>();
    }

    private AdminUserManagementController Controller()
    {
        var controller = new AdminUserManagementController(_model, _personal);
        new MvcHarness().Configure(controller, ["Admin"]);
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "actor"), new Claim(ClaimTypes.Role, "Admin")], "Test"));
        return controller;
    }

    [Test]
    public async Task ExportData_WithoutServiceOrPermission_Forbids()
    {
        var noService = new AdminUserManagementController(_model);
        new MvcHarness().Configure(noService, ["Admin"]);
        noService.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "actor")], "Test"));
        Assert.That(await noService.ExportData("u1", default), Is.InstanceOf<ForbidResult>());

        _personal.CanExportAsync("actor", "u1", Arg.Any<CancellationToken>()).Returns(false);
        Assert.That(await Controller().ExportData("u1", default), Is.InstanceOf<ForbidResult>());
    }

    [Test]
    public async Task ExportData_UnknownUser_IsNotFound()
    {
        _personal.CanExportAsync("actor", "u1", Arg.Any<CancellationToken>()).Returns(true);
        _personal.ExportAsync("u1", Arg.Any<CancellationToken>()).Returns((PersonalDataExport?)null);

        Assert.That(await Controller().ExportData("u1", default), Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task ExportData_ReturnsNoStoreJsonFile()
    {
        _personal.CanExportAsync("actor", "u1", Arg.Any<CancellationToken>()).Returns(true);
        _personal.ExportAsync("u1", Arg.Any<CancellationToken>()).Returns(new PersonalDataExport(
            "u1", DateTime.UtcNow, new Dictionary<string, object?>(), []));
        var controller = Controller();

        var result = (FileContentResult)await controller.ExportData("u1", default);

        Assert.Multiple(() =>
        {
            Assert.That(result.ContentType, Is.EqualTo("application/json"));
            Assert.That(result.FileDownloadName, Is.EqualTo("PersonalData.json"));
            Assert.That(controller.Response.Headers.CacheControl.ToString(), Is.EqualTo("no-store"));
            Assert.That(controller.Response.Headers.Pragma.ToString(), Is.EqualTo("no-cache"));
            Assert.That(System.Text.Encoding.UTF8.GetString(result.FileContents), Does.Contain("\"u1\""));
        });
    }
}
