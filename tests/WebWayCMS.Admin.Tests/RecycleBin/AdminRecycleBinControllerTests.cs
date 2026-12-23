using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.RecycleBin;
using WebWayCMS.Core.Tests;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Admin.Tests.RecycleBin;

[TestFixture]
public class AdminRecycleBinControllerTests
{
    private IRecycleBinService _bin = null!;
    private AdminRecycleBinController _controller = null!;
    private readonly Guid _entry = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _bin = Substitute.For<IRecycleBinService>();
        _controller = new AdminRecycleBinController(_bin);
        new MvcHarness().Configure(_controller, ["Admin"]);
    }

    [TearDown]
    public void TearDown() => _controller.Dispose();

    [Test]
    public void Constructor_Null_Throws() => Assert.That(() => new AdminRecycleBinController(null!), Throws.ArgumentNullException);

    [Test]
    public async Task Restore_Restored_FlashesTheNoticeOrTheDefault_AndGoesBackWithoutTheQuestion()
    {
        _bin.RestoreAsync(_entry, null, Arg.Any<CancellationToken>())
            .Returns(new RecycleBinRestoreResult(true, Notice: "renamed"), new RecycleBinRestoreResult(true));

        var first = (LocalRedirectResult)await _controller.Restore(_entry, null, false, $"/wadmin/recycle-bin?type=pages&restore={_entry}", default);
        var notice = _controller.TempData["Success"];
        var second = (LocalRedirectResult)await _controller.Restore(_entry, Guid.Empty, false, "https://evil.example/", default);

        Assert.Multiple(() =>
        {
            Assert.That(first.Url, Is.EqualTo("/wadmin/recycle-bin?type=pages"));
            Assert.That(notice, Is.EqualTo("renamed"));
            Assert.That(second.Url, Is.EqualTo(RecycleBinRoutes.PagePath));
            Assert.That(_controller.TempData["Success"], Is.EqualTo(AdminRecycleBinController.RestoredMessage));
        });
    }

    [Test]
    public async Task Restore_UnderAChosenParent_OrAtTheTopLevel_PassesIt()
    {
        var parent = Guid.NewGuid();
        _bin.RestoreAsync(Arg.Any<Guid>(), Arg.Any<RestoredParent?>(), Arg.Any<CancellationToken>()).Returns(new RecycleBinRestoreResult(false, "no"));

        await _controller.Restore(_entry, parent, true, null, default);
        await _controller.Restore(_entry, null, true, null, default);

        Assert.Multiple(async () =>
        {
            await _bin.Received(1).RestoreAsync(_entry, new RestoredParent(parent), Arg.Any<CancellationToken>());
            await _bin.Received(1).RestoreAsync(_entry, new RestoredParent(null), Arg.Any<CancellationToken>());
            Assert.That(_controller.TempData["Error"], Is.EqualTo("no"));
        });
    }

    [Test]
    public async Task Restore_NeedingAParent_ComesBackToAskWhere()
    {
        _bin.RestoreAsync(_entry, null, Arg.Any<CancellationToken>())
            .Returns(new RecycleBinRestoreResult(false, RecycleBinStore.ParentGoneMessage, NeedsParent: true));

        var redirect = (LocalRedirectResult)await _controller.Restore(_entry, null, false, "/wadmin/recycle-bin?skip=25", default);

        Assert.Multiple(() =>
        {
            Assert.That(redirect.Url, Is.EqualTo($"/wadmin/recycle-bin?skip=25&restore={_entry}"));
            Assert.That(_controller.TempData["Error"], Is.EqualTo(RecycleBinStore.ParentGoneMessage));
        });
    }

    [Test]
    public async Task Purge_FlashesTheOutcome()
    {
        _bin.PurgeAsync(_entry, Arg.Any<CancellationToken>()).Returns((true, (string?)null), (false, "not allowed"));

        var redirect = (LocalRedirectResult)await _controller.Purge(_entry, "/wadmin/recycle-bin?skip=5", default);
        var purged = _controller.TempData["Success"];
        await _controller.Purge(_entry, null, default);

        Assert.Multiple(() =>
        {
            Assert.That(redirect.Url, Is.EqualTo("/wadmin/recycle-bin?skip=5"));
            Assert.That(purged, Is.EqualTo(AdminRecycleBinController.PurgedMessage));
            Assert.That(_controller.TempData["Error"], Is.EqualTo("not allowed"));
        });
    }

    [Test]
    public async Task Empty_SaysHowManyWentAndStayed_BackToTheFirstPage()
    {
        _bin.EmptyAsync(null, Arg.Any<CancellationToken>()).Returns((4, 0), (3, 2));

        var redirect = (LocalRedirectResult)await _controller.Empty("/wadmin/recycle-bin?skip=25&type=pages", default);
        var all = _controller.TempData["Success"];
        await _controller.Empty(null, default);

        Assert.Multiple(() =>
        {
            Assert.That(redirect.Url, Is.EqualTo("/wadmin/recycle-bin?type=pages"));
            Assert.That(all, Is.EqualTo(AdminRecycleBinController.EmptiedMessage(4, 0)));
            Assert.That(_controller.TempData["Error"], Is.EqualTo(AdminRecycleBinController.EmptiedMessage(3, 2)));
            Assert.That(AdminRecycleBinController.EmptiedMessage(3, 2), Does.Contain("2 kept"));
        });
    }
}
