using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class ContentReadContextTests
{
    private static ClaimsPrincipal Principal(params string[] roles) =>
        new(new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)), "TestAuth"));

    private static IHttpContextAccessor Accessor(HttpContext? context) =>
        new HttpContextAccessor { HttpContext = context };

    private static HttpContext Context(ClaimsPrincipal? user = null, string? previewCookie = null)
    {
        var ctx = new DefaultHttpContext();
        ctx.User = user ?? new ClaimsPrincipal(new ClaimsIdentity());
        ctx.Request.Cookies = previewCookie == null
            ? Substitute.For<IRequestCookieCollection>()
            : Cookies(new Dictionary<string, string> { ["wwcms_preview"] = previewCookie });
        return ctx;
    }

    private static IRequestCookieCollection Cookies(IReadOnlyDictionary<string, string> pairs)
    {
        var cookies = Substitute.For<IRequestCookieCollection>();
        foreach (var pair in pairs)
        {
            string? value;
            cookies.TryGetValue(pair.Key, out value).Returns(callInfo =>
            {
                callInfo[1] = pair.Value;
                return true;
            });
        }

        return cookies;
    }

    [Test]
    public void PublishedContentReadContext_IsAlwaysPublished()
    {
        var context = new PublishedContentReadContext();

        Assert.Multiple(() =>
        {
            Assert.That(context.Mode, Is.EqualTo(ContentReadMode.Published));
            Assert.That(context.Culture, Is.Empty);
            Assert.That(context.Segment, Is.Empty);
            Assert.That(context.Variants.Entries, Is.EqualTo(new[] { ContentVariant.Default }));
        });
    }

    [Test]
    public void PublishedContentReadContext_UsesTheResolverChain()
    {
        var fr = new ContentVariant("fr", string.Empty);

        var context = new PublishedContentReadContext(new FixedVariantResolver(fr));

        Assert.Multiple(() =>
        {
            Assert.That(context.Variants.Entries, Is.EqualTo(new[] { fr, ContentVariant.Default }));
            Assert.That(context.Culture, Is.EqualTo("fr"));
            Assert.That(context.Segment, Is.Empty);
        });
    }

    private sealed class FixedVariantResolver(params ContentVariant[] entries) : IContentVariantResolver
    {
        private readonly ContentVariantChain _chain = new(entries);

        public ContentVariantChain Resolve() => _chain;

        public bool IsCacheable => true;
    }

    [Test]
    public void PublishedContentReadContext_ACultureMarkedAfterTheFirstRead_IsUsed()
    {
        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new("en", true, 0), new("fr", false, 1)]);
        var context = new PublishedContentReadContext(new CultureVariantResolver(site, http), http);

        var before = context.Culture;
        http.HttpContext.Items[CmsRequestCulture.ItemKey] = "fr";
        var marked = context.Variants;
        var again = context.Variants;
        http.HttpContext = null;

        Assert.Multiple(() =>
        {
            Assert.That(before, Is.Empty);
            Assert.That(marked.Entries[0].Culture, Is.EqualTo("fr"));
            Assert.That(again, Is.SameAs(marked), "resolved once per culture");
            Assert.That(context.Variants, Is.SameAs(marked), "a cache factory off the request's flow keeps the chain");
        });
    }

    [Test]
    public void PublishedContentReadContext_NeverReadsASnapshot()
    {
        IContentReadContext context = new PublishedContentReadContext();

        Assert.That(context.Snapshot, Is.Null);
    }

    [Test]
    public void HttpContentUserContext_NullAccessor_Throws()
    {
        Assert.That(() => new HttpContentUserContext(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void HttpContentUserContext_NoHttpContext_ReturnsNull()
    {
        var context = new HttpContentUserContext(Accessor(null));

        Assert.That(context.CurrentUserId, Is.Null);
    }

    [Test]
    public void HttpContentUserContext_NoNameIdentifierClaim_ReturnsNull()
    {
        var context = new HttpContentUserContext(Accessor(Context(Principal("Admin"))));

        Assert.That(context.CurrentUserId, Is.Null);
    }

    [Test]
    public void HttpContentUserContext_NullUser_ReturnsNull()
    {
        var httpContext = Substitute.For<HttpContext>();
        httpContext.User.Returns((ClaimsPrincipal)null!);
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);
        var context = new HttpContentUserContext(accessor);

        Assert.That(context.CurrentUserId, Is.Null);
    }

    [Test]
    public void HttpContentUserContext_InvalidGuidClaim_ReturnsNull()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, "not-a-guid") }, "TestAuth"));
        var context = new HttpContentUserContext(Accessor(Context(user)));

        Assert.That(context.CurrentUserId, Is.Null);
    }

    [Test]
    public void HttpContentUserContext_ValidGuidClaim_ReturnsUserId()
    {
        var expected = Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, expected.ToString()) }, "TestAuth"));
        var context = new HttpContentUserContext(Accessor(Context(user)));

        Assert.That(context.CurrentUserId, Is.EqualTo(expected));
    }
}
