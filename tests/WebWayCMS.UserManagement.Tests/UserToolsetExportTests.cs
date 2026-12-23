using System.Security.Claims;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Mcp;
using WebWayCMS.Tests.Shared;
using WebWayCMS.Users;

namespace WebWayCMS.UserManagement.Tests;

[TestFixture]
public class UserToolsetExportTests
{
    private IUserAdminService _users = null!;
    private IUserManagementModel _model = null!;
    private IPersonalDataService _personal = null!;

    [SetUp]
    public void SetUp()
    {
        _users = Substitute.For<IUserAdminService>();
        _model = Substitute.For<IUserManagementModel>();
        _personal = Substitute.For<IPersonalDataService>();
    }

    private UserToolset Tools(IPersonalDataService? personal, IMcpCaller? caller = null)
        => new(_users, _model, caller ?? new Caller(), new RolePermissions(), personal);

    private sealed class Caller : IMcpCaller
    {
        public ClaimsPrincipal? User { get; } = new(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, "Admin"), new Claim(ClaimTypes.NameIdentifier, "actor")], "Test"));
    }

    [Test]
    public async Task ExportUserData_WithoutServiceOrPermission_Throws()
    {
        Assert.That(async () => await Tools(null).ExportUserData("u1"),
            Throws.TypeOf<McpException>().With.Message.Contains("not available"));

        _personal.CanExportAsync("actor", "u1", Arg.Any<CancellationToken>()).Returns(false);
        Assert.That(async () => await Tools(_personal).ExportUserData("u1"),
            Throws.TypeOf<McpException>().With.Message.Contains("not allowed"));
    }

    [Test]
    public async Task ExportUserData_UnknownUser_Throws_AndReturnsTheExport()
    {
        _personal.CanExportAsync("actor", "u1", Arg.Any<CancellationToken>()).Returns(true);
        _personal.ExportAsync("u1", Arg.Any<CancellationToken>()).Returns((PersonalDataExport?)null);
        Assert.That(async () => await Tools(_personal).ExportUserData("u1"), Throws.TypeOf<McpException>());

        var export = new PersonalDataExport("u1", DateTime.UtcNow, new Dictionary<string, object?>(), []);
        _personal.ExportAsync("u1", Arg.Any<CancellationToken>()).Returns(export);
        Assert.That(await Tools(_personal).ExportUserData("u1"), Is.SameAs(export));
    }
}
