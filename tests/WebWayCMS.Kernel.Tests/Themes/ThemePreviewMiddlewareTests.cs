using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Routing;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class ThemePreviewMiddlewareTests
{
    private readonly IPageThemeResolver _resolver = Substitute.For<IPageThemeResolver>();
    private readonly ThemeContext _themes = new();
    private readonly Guid _pageId = Guid.NewGuid();

    private PageDTO Page() => new() { Version = new ContentVersion { NodeId = _pageId, Node = new ContentNode { Id = _pageId } } };

    [Test]
    public void Constructor_And_NullContext_Throw()
    {
        RequestDelegate next = _ => Task.CompletedTask;
        Assert.Multiple(() =>
        {
            Assert.That(() => new ThemePreviewMiddleware(null!, _themes), Throws.ArgumentNullException);
            Assert.That(() => new ThemePreviewMiddleware(next, null!), Throws.ArgumentNullException);
            Assert.That(() => new ThemePreviewMiddleware(next, _themes).InvokeAsync(null!, _resolver), Throws.ArgumentNullException);
            Assert.That(() => new ThemePreviewMiddleware(next, _themes).InvokeAsync(new DefaultHttpContext(), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task InvokeAsync_NotAPreviewOrNoPage_LeavesTheRequestTheme()
    {
        var seen = new List<(string? Theme, bool Page)>();
        var middleware = new ThemePreviewMiddleware(_ =>
        {
            seen.Add((_themes.Current, _themes.IsPageSpecific));
            return Task.CompletedTask;
        }, _themes);

        var normal = new DefaultHttpContext { Request = { Path = "/about" } };
        normal.Items[CMSRouteTransformer.PageDataItemKey] = Page();
        await middleware.InvokeAsync(normal, _resolver);

        var previewWithoutPage = new DefaultHttpContext { Request = { Path = PreviewConstants.PathPrefix + "/x" } };
        await middleware.InvokeAsync(previewWithoutPage, _resolver);

        Assert.Multiple(() =>
        {
            Assert.That(seen, Has.Count.EqualTo(2));
            Assert.That(seen.All(s => s.Theme == null && !s.Page), Is.True);
        });
        await _resolver.DidNotReceiveWithAnyArgs().ResolvePageThemeAsync(default, default, default);
    }

    [Test]
    public async Task InvokeAsync_PreviewOfAPage_OpensThatPagesTheme()
    {
        _resolver.ResolvePageThemeAsync(_pageId, false, Arg.Any<CancellationToken>()).Returns("Adm");
        (string? Theme, bool Page) seen = default;
        var middleware = new ThemePreviewMiddleware(_ =>
        {
            seen = (_themes.Current, _themes.IsPageSpecific);
            return Task.CompletedTask;
        }, _themes);
        var context = new DefaultHttpContext { Request = { Path = PreviewConstants.PathPrefix + "/" + _pageId } };
        context.Items[CMSRouteTransformer.PageDataItemKey] = Page();

        await middleware.InvokeAsync(context, _resolver);

        Assert.Multiple(() =>
        {
            Assert.That(seen, Is.EqualTo(("Adm", true)));
            Assert.That(_themes.Current, Is.Null);
        });
    }
}
