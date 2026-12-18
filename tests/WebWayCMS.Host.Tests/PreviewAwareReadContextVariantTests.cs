using System.Security.Claims;

using Microsoft.AspNetCore.Http;

using NUnit.Framework;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests;

/// <summary>A draft read on an admin screen pinned to a translation starts the chain with that translation.</summary>
[TestFixture]
public class PreviewAwareReadContextVariantTests
{
    private static readonly ContentVariant Fr = new("fr", string.Empty);
    private static readonly ContentVariant FrVip = new("fr", "vip");

    private static HttpContext DraftContext(string role = PreviewConstants.AdminRole)
    {
        var ctx = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "TestAuth"))
        };
        ctx.Items[PreviewConstants.DraftRequestItemKey] = true;
        return ctx;
    }

    private static PreviewAwareReadContext For(HttpContext? ctx, CountingResolver resolver)
        => new(new HttpContextAccessor { HttpContext = ctx }, resolver);

    [Test]
    public void Variants_DraftPinnedToAVariant_StartsWithIt()
    {
        var ctx = DraftContext();
        ctx.Items[ContentVariantScope.ItemKey] = FrVip;
        var resolver = new CountingResolver(Fr);

        var variants = For(ctx, resolver).Variants;

        Assert.That(variants.Entries, Is.EqualTo(new[] { FrVip, Fr, ContentVariant.Default }));
    }

    [Test]
    public void Variants_SnapshotPinnedToAVariant_StartsWithIt()
    {
        var ctx = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, PreviewConstants.AdminRole)], "TestAuth"))
        };
        ctx.Items[PreviewConstants.SnapshotRequestItemKey] = new ContentReadSnapshot([Guid.NewGuid()], [Guid.NewGuid()]);
        ctx.Items[ContentVariantScope.ItemKey] = FrVip;
        var resolver = new CountingResolver(Fr);

        var context = For(ctx, resolver);

        // A segment entry's captured items carry its segment, so the snapshot read must start with it.
        Assert.Multiple(() =>
        {
            Assert.That(context.Variants.Entries, Is.EqualTo(new[] { FrVip, Fr, ContentVariant.Default }));
            Assert.That(context.Segment, Is.EqualTo("vip"));
        });
    }

    [Test]
    public void Variants_DraftPinnedToTheResolversFirstEntry_KeepsTheResolversChain()
    {
        var ctx = DraftContext();
        ctx.Items[ContentVariantScope.ItemKey] = Fr;
        var resolver = new CountingResolver(Fr);

        Assert.That(For(ctx, resolver).Variants, Is.SameAs(resolver.Chain));
    }

    [Test]
    public void Variants_PinnedButNotADraftRead_OrPinnedToTheDefault_IgnoresThePin()
    {
        var published = new DefaultHttpContext();
        published.Items[ContentVariantScope.ItemKey] = FrVip;
        var pinnedDefault = DraftContext();
        pinnedDefault.Items[ContentVariantScope.ItemKey] = ContentVariant.Default;

        Assert.Multiple(() =>
        {
            Assert.That(For(published, new CountingResolver()).Variants.Entries, Is.EqualTo(new[] { ContentVariant.Default }));
            Assert.That(For(pinnedDefault, new CountingResolver()).Variants.Entries, Is.EqualTo(new[] { ContentVariant.Default }));
            Assert.That(For(null, new CountingResolver()).Variants.Entries, Is.EqualTo(new[] { ContentVariant.Default }));
        });
    }

    [Test]
    public void Variants_AreMemoized_UntilTheRequestCultureOrPinChanges()
    {
        var ctx = DraftContext();
        var resolver = new CountingResolver(Fr);
        var context = For(ctx, resolver);

        _ = context.Variants;
        _ = context.Variants;
        Assert.That(resolver.Calls, Is.EqualTo(1));

        ctx.Items[CmsRequestCulture.ItemKey] = "fr";
        _ = context.Variants;
        Assert.That(resolver.Calls, Is.EqualTo(2));

        ctx.Items[ContentVariantScope.ItemKey] = FrVip;
        Assert.That(context.Variants.Entries[0], Is.EqualTo(FrVip));
        _ = context.Variants;
        Assert.That(resolver.Calls, Is.EqualTo(3), "the same pin reads the memo");
    }

    private sealed class CountingResolver(params ContentVariant[] entries) : IContentVariantResolver
    {
        public ContentVariantChain Chain { get; } = new(entries);

        public int Calls { get; private set; }

        public ContentVariantChain Resolve()
        {
            Calls++;
            return Chain;
        }

        public bool IsCacheable => true;
    }

    [Test]
    public void Variants_ReadOffTheRequestFlow_KeepTheRequestsChain()
    {
        var ctx = new DefaultHttpContext();
        ctx.Items[CmsRequestCulture.ItemKey] = "fr";
        var accessor = new HttpContextAccessor { HttpContext = ctx };
        var resolver = new CountingResolver(Fr);
        var context = new PreviewAwareReadContext(accessor, resolver);
        var first = context.Variants;

        accessor.HttpContext = null;

        Assert.Multiple(() =>
        {
            Assert.That(context.Variants, Is.SameAs(first));
            Assert.That(resolver.Calls, Is.EqualTo(1));
        });
    }
}
