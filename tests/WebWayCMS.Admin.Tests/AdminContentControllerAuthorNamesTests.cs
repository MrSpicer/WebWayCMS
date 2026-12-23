using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminContentControllerAuthorNamesTests
{
    private MvcHarness _harness = null!;
    private RoleGate _gate = null!;
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _handler = null!;
    private IUserAdminService _users = null!;

    [SetUp]
    public void SetUp()
    {
        _harness = new MvcHarness();
        _gate = new RoleGate(() => _harness.User);
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.ContentType.Returns("ct");
        _handler.SupportsVersionHistory.Returns(true);
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);
        _registry.GetHandler("ct").Returns(_handler);
        _registry.All.Returns([_handler]);
        _users = Substitute.For<IUserAdminService>();
    }

    private AdminContentController Controller(IUserAdminService? users = null)
    {
        var controller = new AdminContentController(
            _registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(_registry)),
            lifecycle: _gate, users: users);
        _harness.Configure(controller, ["Admin"]);
        return controller;
    }

    [Test]
    public async Task VersionHistory_FillsAuthorNames_AndLeavesMissingOrNoAuthorUnnamed()
    {
        var id = Guid.NewGuid();
        _users.GetDisplayNamesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string> { [id.ToString()] = "User One" });
        _handler.GetVersionHistoryViewModelAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new VersionHistoryViewModel
            {
                Versions =
                [
                    new VersionItemViewModel { Id = Guid.NewGuid(), CreatedBy = id },
                    new VersionItemViewModel { Id = Guid.NewGuid(), CreatedBy = Guid.NewGuid() },
                ],
            });
        var controller = Controller(_users);

        var view = (ViewResult)await controller.VersionHistory("ct", Guid.NewGuid(), null, default);
        var vm = (VersionHistoryViewModel)view.Model!;

        Assert.Multiple(() =>
        {
            Assert.That(vm.Versions[0].AuthorName, Is.EqualTo("User One"));
            Assert.That(vm.Versions[1].AuthorName, Is.Null);
        });
    }

    [Test]
    public async Task VersionHistory_NoAuthors_SkipsTheLookup()
    {
        _handler.GetVersionHistoryViewModelAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new VersionHistoryViewModel { Versions = [new VersionItemViewModel { Id = Guid.NewGuid() }] });
        var controller = Controller(_users);

        var result = await controller.VersionHistory("ct", Guid.NewGuid(), null, default);

        Assert.That(result, Is.InstanceOf<ViewResult>());
        await _users.DidNotReceiveWithAnyArgs().GetDisplayNamesAsync(default!, default);
    }
}
