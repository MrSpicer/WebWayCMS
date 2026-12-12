using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Pages;

namespace WebWayCMS.Core.Tests.PageLayouts;

[TestFixture]
public class CmsLayoutPageActivatorTests
{
    private IRazorPageActivator _inner = null!;
    private CmsLayoutPageActivator _activator = null!;
    private DefaultHttpContext _http = null!;
    private ViewContext _context = null!;

    [SetUp]
    public void SetUp()
    {
        _inner = Substitute.For<IRazorPageActivator>();
        _activator = new CmsLayoutPageActivator(_inner);
        _http = new DefaultHttpContext();
        _context = new ViewContext { HttpContext = _http };
    }

    private static IRazorPage Page(string path, string? layout = null)
    {
        var page = Substitute.For<IRazorPage>();
        page.Path.Returns(path);
        page.Layout = layout;
        return page;
    }

    [Test]
    public void Constructor_NullInner_Throws()
    {
        Assert.That(() => new CmsLayoutPageActivator(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Mark_ValidatesItsArguments()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => CmsLayoutPageActivator.Mark(null!, "/x"), Throws.ArgumentNullException);
            Assert.That(() => CmsLayoutPageActivator.Mark(_http, " "), Throws.ArgumentException);
        });
    }

    [Test]
    public void Activate_MarkedRequest_SetsTheLayoutOnTheFirstNonViewStartPage_Once()
    {
        CmsLayoutPageActivator.Mark(_http, "/Views/Shared/_LayoutWide.cshtml");
        var viewStart = Page("/Views/_ViewStart.cshtml", "_Layout");
        var view = Page("/Views/Home/Index.cshtml", "_Layout");
        var partial = Page("/Views/Shared/_Partial.cshtml");

        _activator.Activate(viewStart, _context);
        _activator.Activate(view, _context);
        _activator.Activate(partial, _context);

        Assert.Multiple(() =>
        {
            Assert.That(viewStart.Layout, Is.EqualTo("_Layout"), "a view start keeps its own assignment");
            Assert.That(view.Layout, Is.EqualTo("/Views/Shared/_LayoutWide.cshtml"));
            Assert.That(partial.Layout, Is.Null, "the mark is used once");
            Assert.That(_http.Items.ContainsKey(CmsLayoutPageActivator.PendingLayoutItemKey), Is.False);
        });
        _inner.Received(3).Activate(Arg.Any<IRazorPage>(), _context);
    }

    [Test]
    public void Activate_UnmarkedRequest_LeavesThePageAlone()
    {
        var view = Page("/Views/Home/Index.cshtml", "_LayoutAdmin");

        _activator.Activate(view, _context);

        Assert.That(view.Layout, Is.EqualTo("_LayoutAdmin"));
    }

    [Test]
    public void Activate_NoPageNoContextOrNoHttpContext_OnlyDelegates()
    {
        CmsLayoutPageActivator.Mark(_http, "/Views/Shared/_Layout.cshtml");
        var noPath = Page(null!);

        Assert.Multiple(() =>
        {
            Assert.That(() => _activator.Activate(null!, _context), Throws.Nothing);
            Assert.That(() => _activator.Activate(Page("/a.cshtml"), null!), Throws.Nothing);
            Assert.That(() => _activator.Activate(Page("/a.cshtml"), new ViewContext()), Throws.Nothing);
        });
        Assert.That(_http.Items.ContainsKey(CmsLayoutPageActivator.PendingLayoutItemKey), Is.True);

        _activator.Activate(noPath, _context);
        Assert.That(noPath.Layout, Is.EqualTo("/Views/Shared/_Layout.cshtml"), "a page without a path is not a view start");
    }
}
