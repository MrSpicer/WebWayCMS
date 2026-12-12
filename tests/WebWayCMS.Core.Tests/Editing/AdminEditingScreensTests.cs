using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Editing;

namespace WebWayCMS.Core.Tests.Editing;

[TestFixture]
public class AdminEditingScreensTests
{
    private IEditingAwarenessModel _model = null!;
    private Controller _controller = null!;
    private readonly Guid _node = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _model = Substitute.For<IEditingAwarenessModel>();
        _model.Enabled.Returns(true);
        _model.HeartbeatSeconds.Returns(15);
        _model.DescribeScreenAsync("pages", _node, EditorScreen.Form, Arg.Any<CancellationToken>())
            .Returns(new EditingScreen("pages", _node, null, EditorScreen.Form, 10));
        _controller = new AdminEditingController(_model);
    }

    private EditingAwarenessViewModel? Stored() =>
        _controller.ViewData[EditingAwarenessViewModel.ViewDataKey] as EditingAwarenessViewModel;

    [Test]
    public void DescribeAsync_NullController_Throws() =>
        Assert.That(() => AdminEditingScreens.DescribeAsync(null!, _model, "pages", _node, EditorScreen.Form), Throws.ArgumentNullException);

    [Test]
    public async Task DescribeAsync_NoModelOrDisabled_StoresNothing()
    {
        await AdminEditingScreens.DescribeAsync(_controller, null, "pages", _node, EditorScreen.Form);
        _model.Enabled.Returns(false);
        await AdminEditingScreens.DescribeAsync(_controller, _model, "pages", _node, EditorScreen.Form);

        Assert.That(Stored(), Is.Null);
    }

    [TestCase(null, 10)]
    [TestCase(-1L, 10)]
    [TestCase(12L, 10)]
    [TestCase(10L, 10)]
    [TestCase(4L, 4)]
    public async Task DescribeAsync_StoresTheScreen_EarlierPostedCursorWins(long? posted, long expected)
    {
        await AdminEditingScreens.DescribeAsync(_controller, _model, "pages", _node, EditorScreen.Form, posted);

        Assert.That(Stored(), Is.EqualTo(new EditingAwarenessViewModel(
            new EditingScreen("pages", _node, null, EditorScreen.Form, expected), 15)));
    }

    [Test]
    public void PostedCursor_NullRequest_Throws() =>
        Assert.That(() => AdminEditingScreens.PostedCursor(null!), Throws.ArgumentNullException);

    [Test]
    public void PostedCursor_ReadsTheFormField()
    {
        static HttpRequest Form(string? value)
        {
            var context = new DefaultHttpContext();
            context.Request.ContentType = "application/x-www-form-urlencoded";
            var fields = new Dictionary<string, StringValues>();
            if (value != null)
                fields[EditingAwarenessViewModel.CursorFieldName] = value;
            context.Request.Form = new FormCollection(fields);
            return context.Request;
        }

        Assert.Multiple(() =>
        {
            Assert.That(AdminEditingScreens.PostedCursor(new DefaultHttpContext().Request), Is.Null);
            Assert.That(AdminEditingScreens.PostedCursor(Form(null)), Is.Null);
            Assert.That(AdminEditingScreens.PostedCursor(Form("x")), Is.Null);
            Assert.That(AdminEditingScreens.PostedCursor(Form("7")), Is.EqualTo(7));
        });
    }
}
