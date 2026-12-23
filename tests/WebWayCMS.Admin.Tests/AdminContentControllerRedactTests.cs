using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Services.Redaction;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class AdminContentControllerRedactTests
{
    private MvcHarness _harness = null!;
    private RoleGate _gate = null!;
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _handler = null!;
    private IContentRedactionService _redaction = null!;

    [SetUp]
    public void SetUp()
    {
        _harness = new MvcHarness();
        _gate = new RoleGate(() => _harness.User);
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.ContentType.Returns("ct");
        _handler.SupportsVersionHistory.Returns(true);
        _registry.GetHandler("ct").Returns(_handler);
        _registry.All.Returns([_handler]);
        _redaction = Substitute.For<IContentRedactionService>();
    }

    private AdminContentController Controller(IContentRedactionService? redaction)
    {
        var controller = new AdminContentController(
            _registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(_registry)),
            lifecycle: _gate, redaction: redaction);
        _harness.Configure(controller, ["Admin"]);
        return controller;
    }

    [Test]
    public async Task Redact_UnsupportedTypeOrMissingService_IsNotFound()
    {
        _handler.SupportsVersionHistory.Returns(false);
        Assert.That(await Controller(_redaction).Redact("ct", Guid.NewGuid(), "x", "y", null, default), Is.InstanceOf<NotFoundResult>());

        _handler.SupportsVersionHistory.Returns(true);
        Assert.That(await Controller(null).Redact("ct", Guid.NewGuid(), "x", "y", null, default), Is.InstanceOf<NotFoundResult>());
    }

    [Test]
    public async Task Redact_ReportsCountsWithoutTheText_AndRedirects()
    {
        var id = Guid.NewGuid();
        _redaction.RedactAsync("ct", id, "John", "Anon", Arg.Any<CancellationToken>())
            .Returns(ContentRedactionResult.Ok(2, 3));
        var controller = Controller(_redaction);

        var result = await controller.Redact("ct", id, "John", "Anon", "/wadmin/ct", default);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
            Assert.That(controller.TempData["Success"], Is.EqualTo("Redacted 3 occurrence(s) in 2 version(s)."));
        });
    }

    [Test]
    public async Task Redact_NoMatchFlash_DefaultsReplacement_AndFailureMessage()
    {
        _redaction.RedactAsync("ct", Arg.Any<Guid>(), "none", "[redacted]", Arg.Any<CancellationToken>())
            .Returns(ContentRedactionResult.Ok(0, 0));
        var previous = Controller(_redaction);
        await previous.Redact("ct", Guid.NewGuid(), "none", null, null, default);
        Assert.That(previous.TempData["Success"], Is.EqualTo("No matching text was found."));

        _redaction.RedactAsync("ct", Arg.Any<Guid>(), "x", "y", Arg.Any<CancellationToken>())
            .Returns(ContentRedactionResult.Fail("nope"));
        var failed = Controller(_redaction);
        await failed.Redact("ct", Guid.NewGuid(), "x", "y", null, default);
        Assert.That(failed.TempData["Error"], Is.EqualTo("nope"));
    }
}
