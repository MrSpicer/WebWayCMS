using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Services.Themes;

namespace WebWayCMS.Core.Tests.Themes;

[TestFixture]
public class PageThemeRequestTests
{
    [Test]
    public void SetAndTryGet_UseTheRequestItem()
    {
        var context = new DefaultHttpContext();

        Assert.That(PageThemeRequest.TryGet(context, out var absent), Is.False);
        Assert.That(absent, Is.Null);

        PageThemeRequest.Set(context, "Acme");
        Assert.That(PageThemeRequest.TryGet(context, out var present), Is.True);
        Assert.That(present, Is.EqualTo("Acme"));

        PageThemeRequest.Set(context, null);
        Assert.That(PageThemeRequest.TryGet(context, out var none), Is.True);
        Assert.That(none, Is.Null);

        PageThemeRequest.Set(null, "Acme");
        Assert.That(PageThemeRequest.TryGet(null, out _), Is.False);
    }
}
