using System.Security.Claims;

using Microsoft.AspNetCore.Mvc.ViewComponents;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Users;
using WebWayCMS.PersonalData;
using WebWayCMS.Tests.Shared;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Presentation.Tests;

[TestFixture]
public class UsersViewComponentPersonalDataTests
{
    [Test]
    public async Task Detail_IncludesTheScheduledPublishesToCancel()
    {
        var users = Substitute.For<IUserAdminService>();
        users.ListRolesAsync(Arg.Any<CancellationToken>()).Returns([]);
        users.GetAsync("u1", Arg.Any<CancellationToken>()).Returns(new UserDetail(
            "u1", "person@example.com", true, null, null, null, null, [], UserStatus.Deleted, false, true, false, 0, [], 0,
            null, 0, null, null, null));
        IReadOnlyList<PersonalDataScheduledPublish> schedules =
            [new PersonalDataScheduledPublish(Guid.NewGuid(), "pages", "Title", "", "", "Publish", DateTime.UtcNow, null, Guid.NewGuid())];
        var personal = Substitute.For<IPersonalDataService>();
        personal.ListScheduledPublishesAsync("u1", Arg.Any<CancellationToken>()).Returns(schedules);
        var component = new UsersViewComponent(users, personal);
        var widget = WidgetComponentHarness.Attach(component, services => services.AddSingleton<IPermissionService>(new RolePermissions()));
        widget.Hit("Users", WidgetRenderMode.Admin, "default", "admin.default");
        component.HttpContext.Request.Path = "/wadmin/users";
        component.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "actor"), new Claim(ClaimTypes.Role, "Admin")], "Test"));

        var result = await component.InvokeAsync(new UsersWidgetConfiguration { UserId = "u1", ZoneItemNodeId = Guid.NewGuid() });

        var vm = (UserDetailViewModel)ViewComponentHarness.Model(result)!;
        Assert.That(vm.ScheduledPublishes, Is.SameAs(schedules));
    }
}
