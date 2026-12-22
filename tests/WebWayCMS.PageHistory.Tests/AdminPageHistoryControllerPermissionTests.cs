using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Models.PageHistory;

namespace WebWayCMS.Core.Tests;

/// <summary>Every page-history action needs restore on the page.</summary>
[TestFixture]
public class AdminPageHistoryControllerPermissionTests
{
    private readonly Guid _page = Guid.NewGuid();

    private static async Task<(IActionResult? Result, bool Ran)> RunAsync(AdminPageHistoryController controller, IDictionary<string, object?> arguments)
    {
        new MvcHarness().Configure(controller, ["Editor"]);
        var context = new ActionExecutingContext(
            new ActionContext(controller.HttpContext, new RouteData(), new ActionDescriptor()),
            [], arguments, controller);
        var ran = false;
        await controller.OnActionExecutionAsync(context, () =>
        {
            ran = true;
            return Task.FromResult<ActionExecutedContext>(null!);
        });
        return (context.Result, ran);
    }

    [Test]
    public async Task OnActionExecutionAsync_RunsTheActionOnlyForWhoMayRestoreThePage()
    {
        var items = Substitute.For<IItemPermissions>();
        items.AllowsAsync(Arg.Any<System.Security.Claims.ClaimsPrincipal>(), ContentPermissions.Restore, _page, null, Arg.Any<CancellationToken>())
            .Returns(true);
        var model = Substitute.For<IPageHistoryModel>();

        var allowed = await RunAsync(new AdminPageHistoryController(model, items: items), new Dictionary<string, object?> { ["pageNodeId"] = _page });
        var otherPage = await RunAsync(new AdminPageHistoryController(model, items: items), new Dictionary<string, object?> { ["pageNodeId"] = Guid.NewGuid() });
        var noPage = await RunAsync(new AdminPageHistoryController(model, items: items), new Dictionary<string, object?>());
        var noRules = await RunAsync(new AdminPageHistoryController(model), new Dictionary<string, object?> { ["pageNodeId"] = _page });

        Assert.Multiple(() =>
        {
            Assert.That(allowed.Ran, Is.True);
            Assert.That(allowed.Result, Is.Null);
            foreach (var refused in new[] { otherPage, noPage, noRules })
            {
                Assert.That(refused.Ran, Is.False);
                Assert.That(refused.Result, Is.InstanceOf<ForbidResult>());
            }
        });
    }

    [Test]
    public void OnActionExecutionAsync_NullArguments_Throw()
    {
        var controller = new AdminPageHistoryController(Substitute.For<IPageHistoryModel>());
        Assert.Multiple(() =>
        {
            Assert.That(() => controller.OnActionExecutionAsync(null!, () => Task.FromResult<ActionExecutedContext>(null!)), Throws.ArgumentNullException);
            Assert.That(() => controller.OnActionExecutionAsync(
                new ActionExecutingContext(new ActionContext(new Microsoft.AspNetCore.Http.DefaultHttpContext(), new RouteData(), new ActionDescriptor()), [], new Dictionary<string, object?>(), controller),
                null!), Throws.ArgumentNullException);
        });
    }
}
