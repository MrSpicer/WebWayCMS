using System.Security.Claims;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Caching;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Host.Tests.Caching;

[TestFixture]
public class CmsPublicOutputCachePolicyTests
{
    private CmsCacheGeneration _generation = null!;
    private CmsPublicOutputCachePolicy _policy = null!;

    [SetUp]
    public void SetUp()
    {
        _generation = new CmsCacheGeneration();
        _policy = new CmsPublicOutputCachePolicy(
            _generation,
            Options.Create(new CacheOptions()),
            Uncached("/mcp", "/media", "/Identity"));
    }

    /// <summary>The paths modules add.</summary>
    private static IOptions<UncachedPathOptions> Uncached(params string[] paths)
    {
        var options = new UncachedPathOptions();
        options.Paths.UnionWith(paths);
        return Options.Create(options);
    }

    private static OutputCacheContext NewContext(
        string path, string method = "GET", ClaimsPrincipal? user = null, IContentVariantResolver? resolver = null)
    {
        var httpContext = new DefaultHttpContext
        {
            Request = { Path = path, Method = method },
            RequestServices = Services(resolver),
        };
        if (user is not null)
            httpContext.User = user;
        return new OutputCacheContext { HttpContext = httpContext };
    }

    private static IServiceProvider Services(IContentVariantResolver? resolver = null)
        => new ServiceCollection()
            .AddSingleton<IContentVariantResolver>(resolver ?? new DefaultContentVariantResolver())
            .BuildServiceProvider();

    /// <summary>A request that resolved no variant resolver at all.</summary>
    private static IServiceProvider NoResolverServices() => new ServiceCollection().BuildServiceProvider();

    /// <summary>A resolver a test can point at a chain and turn caching off with.</summary>
    private sealed class TestVariantResolver(ContentVariantChain chain, bool cacheable = true) : IContentVariantResolver
    {
        public ContentVariantChain Resolve() => chain;

        public bool IsCacheable { get; } = cacheable;
    }

    private static ClaimsPrincipal Authenticated() =>
        new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "someone") }, "test"));

    [Test]
    public void Ctor_NullArguments_Throw()
    {
        Assert.That(() => new CmsPublicOutputCachePolicy(null!, Options.Create(new CacheOptions()), Uncached("/mcp", "/media", "/Identity")),
            Throws.ArgumentNullException);
        Assert.That(() => new CmsPublicOutputCachePolicy(_generation, null!, Uncached("/mcp", "/media", "/Identity")),
            Throws.ArgumentNullException);
        Assert.That(() => new CmsPublicOutputCachePolicy(_generation, Options.Create(new CacheOptions()), null!),
            Throws.ArgumentNullException);
    }

    [Test]
    public async Task CacheRequestAsync_AnonymousGetOnPublicPath_EnablesCachingWithGenerationVaryAndQueryVary()
    {
        _generation.Advance(4);
        var context = NewContext("/");

        await _policy.CacheRequestAsync(context);

        Assert.Multiple(() =>
        {
            Assert.That(context.EnableOutputCaching, Is.True);
            Assert.That(context.AllowCacheLookup, Is.True);
            Assert.That(context.AllowCacheStorage, Is.True);
            Assert.That(context.CacheVaryByRules.VaryByValues["gen"], Is.EqualTo("4.0"));
            Assert.That(context.CacheVaryByRules.QueryKeys, Is.EqualTo("*"));
            Assert.That(context.Tags, Does.Contain(CmsPublicOutputCachePolicy.Tag));
            Assert.That(context.ResponseExpirationTimeSpan, Is.EqualTo(new CacheOptions().OutputCacheExpiration));
            Assert.That(context.HttpContext.Items["CmsCache:Generation"], Is.EqualTo("4.0"));
        });
    }

    [Test]
    public async Task CacheRequestAsync_VariantResolver_VariesByTheChainKey()
    {
        var chain = new ContentVariantChain([new ContentVariant("fr-ca", string.Empty)]);
        var context = NewContext("/", resolver: new TestVariantResolver(chain));

        await _policy.CacheRequestAsync(context);

        Assert.Multiple(() =>
        {
            Assert.That(context.EnableOutputCaching, Is.True);
            Assert.That(context.CacheVaryByRules.VaryByValues["variant"], Is.EqualTo(chain.Key));
        });
    }

    [Test]
    public async Task CacheRequestAsync_NoVariantResolver_IsCacheableOnTheDefaultChain()
    {
        var httpContext = new DefaultHttpContext
        {
            Request = { Path = "/", Method = HttpMethods.Get },
            RequestServices = NoResolverServices(),
        };
        var context = new OutputCacheContext { HttpContext = httpContext };

        await _policy.CacheRequestAsync(context);

        Assert.Multiple(() =>
        {
            Assert.That(context.EnableOutputCaching, Is.True);
            Assert.That(context.CacheVaryByRules.VaryByValues["variant"], Is.EqualTo(ContentVariantChain.Default.Key));
        });
    }

    [Test]
    public async Task CacheRequestAsync_NonCacheableResolver_DisablesCaching()
    {
        var context = NewContext("/", resolver: new TestVariantResolver(ContentVariantChain.Default, cacheable: false));

        await _policy.CacheRequestAsync(context);

        Assert.Multiple(() =>
        {
            Assert.That(context.EnableOutputCaching, Is.False);
            Assert.That(context.AllowCacheLookup, Is.False);
            Assert.That(context.AllowCacheStorage, Is.False);
        });
    }

    [Test]
    public async Task CacheRequestAsync_HeadRequest_EnablesCaching()
    {
        var context = NewContext("/about", HttpMethods.Head);

        await _policy.CacheRequestAsync(context);

        Assert.That(context.EnableOutputCaching, Is.True);
    }

    [Test]
    public async Task CacheRequestAsync_PostRequest_DisablesCaching()
    {
        var context = NewContext("/", HttpMethods.Post);

        await _policy.CacheRequestAsync(context);

        Assert.Multiple(() =>
        {
            Assert.That(context.EnableOutputCaching, Is.False);
            Assert.That(context.CacheVaryByRules.VaryByValues, Is.Empty);
            Assert.That(context.Tags, Is.Empty);
        });
    }

    [Test]
    public async Task CacheRequestAsync_AuthenticatedUser_DisablesCaching()
    {
        var context = NewContext("/", user: Authenticated());

        await _policy.CacheRequestAsync(context);

        Assert.That(context.EnableOutputCaching, Is.False);
    }

    [Test]
    public async Task CacheRequestAsync_AuthorizationHeaderPresent_DisablesCaching()
    {
        var context = NewContext("/");
        context.HttpContext.Request.Headers["Authorization"] = "Bearer x";

        await _policy.CacheRequestAsync(context);

        Assert.That(context.EnableOutputCaching, Is.False);
    }

    [TestCase("/wadmin")]
    [TestCase("/wadmin/users")]
    [TestCase("/wadmin/")]
    [TestCase("/WADMIN/ROLES")]
    [TestCase("/_preview/123e4567-e89b-12d3-a456-426614174000")]
    [TestCase("/Identity/Account/Login")]
    [TestCase("/api/contentzones")]
    [TestCase("/mcp")]
    [TestCase("/media/deadbeef/image.png")]
    [TestCase("/_content/WebWayCMS.Accounts/css/admin.abc123.css")]
    [TestCase("/.well-known/oauth-protected-resource")]
    public async Task CacheRequestAsync_ExcludedPath_DisablesCaching(string path)
    {
        var context = NewContext(path);

        await _policy.CacheRequestAsync(context);

        Assert.That(context.EnableOutputCaching, Is.False, $"path: {path}");
    }

    [TestCase("/wadmin-x")]
    [TestCase("/apix")]
    [TestCase("/mediacenter")]
    [TestCase("/home")]
    public async Task CacheRequestAsync_SimilarButNotSegmentBoundaries_EnablesCaching(string path)
    {
        var context = NewContext(path);

        await _policy.CacheRequestAsync(context);

        Assert.That(context.EnableOutputCaching, Is.True, $"path: {path}");
    }

    [Test]
    public async Task CacheRequestAsync_NullPathValue_TreatsAsEmptyPath()
    {
        var httpContext = new DefaultHttpContext
        {
            Request = { Path = new PathString((string?)null), Method = "GET" },
            RequestServices = Services(),
        };
        var context = new OutputCacheContext { HttpContext = httpContext };

        await _policy.CacheRequestAsync(context);

        Assert.That(context.EnableOutputCaching, Is.True);
    }

    [Test]
    public async Task CacheRequestAsync_PathAModuleAdds_IsExcluded()
    {
        var policy = new CmsPublicOutputCachePolicy(
            _generation,
            Options.Create(new CacheOptions()),
            Uncached("/agent"));

        var excluded = NewContext("/agent");
        var similar = NewContext("/agent-x");
        await policy.CacheRequestAsync(excluded);
        await policy.CacheRequestAsync(similar);

        Assert.Multiple(() =>
        {
            Assert.That(excluded.EnableOutputCaching, Is.False);
            Assert.That(similar.EnableOutputCaching, Is.True);
        });
    }

    [Test]
    public async Task ServeFromCacheAsync_FollowsEnableOutputCaching()
    {
        var enabled = NewContext("/");
        enabled.EnableOutputCaching = true;
        var disabled = NewContext("/");
        disabled.EnableOutputCaching = false;

        await _policy.ServeFromCacheAsync(enabled);
        await _policy.ServeFromCacheAsync(disabled);

        Assert.Multiple(() =>
        {
            Assert.That(enabled.AllowCacheLookup, Is.True);
            Assert.That(disabled.AllowCacheLookup, Is.False);
        });
    }

    [Test]
    public async Task ServeResponseAsync_CacheableResponse_AllowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.True);
    }

    [Test]
    public async Task ServeResponseAsync_StaticAssetEndpoint_DisallowsStorage()
    {
        var context = NewContext("/css/site.abc123.css");
        await _policy.CacheRequestAsync(context);
        context.HttpContext.SetEndpoint(new Endpoint(
            null,
            new EndpointMetadataCollection(new StaticAssetDescriptor
            {
                Route = "css/site.abc123.css",
                AssetPath = "css/site.css",
            }),
            "static asset"));
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [Test]
    public async Task ServeResponseAsync_NonStaticAssetEndpoint_AllowsStorage()
    {
        var context = NewContext("/");
        await _policy.CacheRequestAsync(context);
        context.HttpContext.SetEndpoint(new Endpoint(null, EndpointMetadataCollection.Empty, "page"));
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.True);
    }

    [Test]
    public async Task ServeResponseAsync_CachingNotEnabled_DisallowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = false;
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [Test]
    public async Task ServeResponseAsync_Non200_DisallowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status404NotFound;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [Test]
    public async Task ServeResponseAsync_SetCookieHeader_DisallowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        context.HttpContext.Response.Headers["Set-Cookie"] = "theme=dark";

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [TestCase("no-store")]
    [TestCase("private, max-age=60")]
    [TestCase("max-age=60, NO-STORE")]
    public async Task ServeResponseAsync_NoStoreOrPrivateCacheControl_DisallowsStorage(string cacheControl)
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        context.HttpContext.Response.Headers["Cache-Control"] = cacheControl;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False, $"Cache-Control: {cacheControl}");
    }

    [Test]
    public async Task ServeResponseAsync_NoGenerationRecorded_DisallowsStorage()
    {
        // EnableOutputCaching set without CacheRequestAsync running: no generation in the items.
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [Test]
    public async Task ServeResponseAsync_GenerationNotStoredAsString_DisallowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        context.HttpContext.Items[CmsPublicOutputCachePolicy.GenerationItemKey] = 4L;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [Test]
    public async Task ServeResponseAsync_GenerationMovedMeanwhile_DisallowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;

        _generation.Advance(1);

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [Test]
    public async Task ServeResponseAsync_LocalEpochMovedMeanwhile_DisallowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;

        _generation.AdvanceLocal();

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [Test]
    public async Task ServeResponseAsync_DraftMarkedDuringRender_DisallowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        context.HttpContext.Items[PreviewConstants.DraftRequestItemKey] = true;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [Test]
    public async Task ServeResponseAsync_DraftKeyPresentButNotTrue_AllowsStorage()
    {
        // A draft mark that is not exactly true (PreviewConstants stores true) is not a draft mark.
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        context.HttpContext.Items[PreviewConstants.DraftRequestItemKey] = false;

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.True);
    }

    [Test]
    public async Task ServeResponseAsync_SnapshotMarkedDuringRender_DisallowsStorage()
    {
        var context = NewContext("/");
        context.EnableOutputCaching = true;
        await _policy.CacheRequestAsync(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        context.HttpContext.Items[PreviewConstants.SnapshotRequestItemKey] =
            new ContentReadSnapshot(new[] { Guid.NewGuid() }, new[] { Guid.NewGuid() });

        await _policy.ServeResponseAsync(context);

        Assert.That(context.AllowCacheStorage, Is.False);
    }

    [TestCase("/healthz/live")]
    [TestCase("/healthz/ready")]
    public async Task CacheRequestAsync_DefaultHealthPath_DisablesCaching(string path)
    {
        var context = NewContext(path);

        await _policy.CacheRequestAsync(context);

        Assert.That(context.EnableOutputCaching, Is.False, $"path: {path}");
    }

    [Test]
    public async Task CacheRequestAsync_ConfiguredHealthPath_DisablesCachingOnlyThere()
    {
        var policy = new CmsPublicOutputCachePolicy(
            _generation,
            Options.Create(new CacheOptions()),
            Uncached("/mcp", "/media", "/Identity"),
            Options.Create(new CmsHealthCheckOptions { LivePath = "/up", ReadyPath = "/ready" }));
        var health = NewContext("/ready");
        var oldDefault = NewContext("/healthz/ready");

        await policy.CacheRequestAsync(health);
        await policy.CacheRequestAsync(oldDefault);

        Assert.Multiple(() =>
        {
            Assert.That(health.EnableOutputCaching, Is.False);
            Assert.That(oldDefault.EnableOutputCaching, Is.True);
        });
    }

    [Test]
    public async Task CacheRequestAsync_VariesByHostAndByTheResolvedSite()
    {
        var site = Guid.NewGuid();
        var registry = Substitute.For<ISiteRegistry>();
        registry.FindHostname("shop.example.com").Returns(new SiteHostnameInfo(site, WebWayCMS.Data.Models.SiteHostnameKind.Both));
        var resolved = NewContext("/");
        resolved.HttpContext.Request.Host = new HostString("shop.example.com");
        new SiteResolver(registry, Options.Create(new SiteOptions())).Resolve(resolved.HttpContext);
        var siteless = NewContext("/");
        new SiteResolver(registry, Options.Create(new SiteOptions { UnknownHost = UnknownHostMode.NotFound })).Resolve(siteless.HttpContext);
        var unresolved = NewContext("/");

        await _policy.CacheRequestAsync(resolved);
        await _policy.CacheRequestAsync(siteless);
        await _policy.CacheRequestAsync(unresolved);

        Assert.Multiple(() =>
        {
            Assert.That(resolved.CacheVaryByRules.VaryByHost, Is.True);
            Assert.That(resolved.CacheVaryByRules.VaryByValues["site"], Is.EqualTo(site.ToString()));
            Assert.That(siteless.CacheVaryByRules.VaryByValues["site"], Is.Empty);
            Assert.That(unresolved.CacheVaryByRules.VaryByValues["site"], Is.Empty);
        });
    }

    /// <summary>A tenant's pages carry its own stamp and tag; anything else counts for the default tenant.</summary>
    [TestCase("tenant", true)]
    [TestCase("default", false)]
    [TestCase("no site", false)]
    [TestCase("no scope", false)]
    public async Task CacheRequestAsync_StampsAndTagsPerTenant(string of, bool own)
    {
        var tenant = Guid.NewGuid();
        var defaultTenant = Guid.NewGuid();
        var site = Guid.NewGuid();
        var siteContext = Substitute.For<ISiteContext>();
        siteContext.SiteId.Returns(_ => of switch
        {
            "no scope" => throw new InvalidOperationException(),
            "no site" => null,
            _ => site
        });
        var sites = Substitute.For<ISiteRegistry>();
        sites.DefaultTenantId.Returns(defaultTenant);
        sites.TenantOfSite(site).Returns(of == "tenant" ? tenant : defaultTenant);
        _generation.Advance(4);
        _generation.Advance(tenant, 7);
        var policy = new CmsPublicOutputCachePolicy(_generation, Options.Create(new CacheOptions()), Uncached(), null, siteContext, sites);
        var context = NewContext("/");

        await policy.CacheRequestAsync(context);

        Assert.That(context.CacheVaryByRules.VaryByValues["gen"], Is.EqualTo(own ? "7.0" : "4.0"));
        Assert.That(context.Tags, Is.EqualTo(new[] { CmsPublicOutputCachePolicy.Tag + (own ? $":{tenant}" : string.Empty) }));

        // A publish on the default site during the render doesn't stop a tenant's page from being stored.
        _generation.Advance(5);
        await policy.ServeResponseAsync(context);
        Assert.That(context.AllowCacheStorage, Is.EqualTo(own));
    }

    [Test]
    public async Task CacheRequestAsync_WithoutASiteRegistry_CountsForTheDefaultTenant()
    {
        var context = NewContext("/");

        await new CmsPublicOutputCachePolicy(_generation, Options.Create(new CacheOptions()), Uncached(), null, Substitute.For<ISiteContext>())
            .CacheRequestAsync(context);

        Assert.That(context.Tags, Is.EqualTo(new[] { CmsPublicOutputCachePolicy.Tag }));
    }

    [TestCase("/shared/items", "Origin,X-Kind")]
    [TestCase("/shared-else", "")]
    public async Task CacheRequestAsync_VariesByTheHeadersOfItsPath(string path, string expected)
    {
        var vary = new OutputCacheVaryOptions();
        vary.HeadersByPath["/shared"] = "Origin, X-Kind";
        var policy = new CmsPublicOutputCachePolicy(
            _generation, Options.Create(new CacheOptions()), Uncached(), vary: Options.Create(vary));
        var context = NewContext(path);

        await policy.CacheRequestAsync(context, CancellationToken.None);

        Assert.That(string.Join(",", context.CacheVaryByRules.HeaderNames.ToArray()), Is.EqualTo(expected));
    }
}
