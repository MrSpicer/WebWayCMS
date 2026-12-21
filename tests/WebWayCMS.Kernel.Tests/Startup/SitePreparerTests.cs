using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class SitePreparerTests
{
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid Elsewhere = Guid.NewGuid();

    private IHost _host = null!;
    private ServiceProvider _provider = null!;
    private IProvisioningLock _lock = null!;
    private IAsyncDisposable _held = null!;
    private List<(Guid? Site, Guid? Tenant, bool FailsTenant)> _ran = null!;

    private void Build(bool started = true, bool withLock = true)
    {
        _ran = [];
        _held = Substitute.For<IAsyncDisposable>();
        _lock = Substitute.For<IProvisioningLock>();
        _lock.AcquireAsync(Arg.Any<CancellationToken>()).Returns(_held);
        var lifetime = Substitute.For<IHostApplicationLifetime>();
        lifetime.ApplicationStarted.Returns(new CancellationToken(started));
        var sites = Substitute.For<ISiteRegistry>();
        sites.SiteIds.Returns([Elsewhere, Site]);
        sites.TenantOfSite(Arg.Any<Guid?>()).Returns(TenantDefaults.DefaultTenantId);
        sites.TenantIds.Returns([TenantDefaults.DefaultTenantId]);
        _host = Substitute.For<IHost>();
        var services = new ServiceCollection().AddSingleton(lifetime).AddSingleton(sites).AddSingleton<ISiteScope>(new SiteScope())
            .AddSingleton(_ => _host);
        if (withLock)
            services.AddSingleton(_lock);
        _provider = services.BuildServiceProvider();
        _host.Services.Returns(_provider);
    }

    [TearDown]
    public void TearDown() => _provider?.Dispose();

    private SitePreparer New(bool fails = false, bool provision = true)
        => new(_provider, Options.Create(new TenancyOptions { Provision = provision }), (host, failsTenant) =>
            host.ForEachSite(throwOnError: false, _ => { }, _ =>
            {
                _ran.Add((new SiteScope().SiteId, TenantOverrideScope.TenantId, failsTenant));
                if (fails)
                    throw new InvalidOperationException("down");
            }));

    [TestCase(true)]
    [TestCase(false)]
    public async Task ItRunsTheBootsSteps_ForTheGivenSitesOnly_OutsideTheCallersScope(bool withLock)
    {
        Build(withLock: withLock);
        using var caller = new SiteScope().Use(Elsewhere);
        using var tenant = TenantOverrideScope.Use(Guid.NewGuid());

        Assert.That(await New().PrepareAsync([Site], failsTenant: true), Is.True);

        Assert.That(_ran, Is.EqualTo(new (Guid?, Guid?, bool)[] { (Site, null, true) }));
        await _held.Received(withLock ? 1 : 0).DisposeAsync();
    }

    [Test]
    public async Task AFailedStep_OrLock_IsReported()
    {
        Build();
        Assert.That(await New(fails: true).PrepareAsync([Site], false), Is.False);

        _lock.AcquireAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<IAsyncDisposable>(new TimeoutException()));
        Assert.That(await New().PrepareAsync([Site], false), Is.False);
    }

    [Test]
    public async Task NothingToDo_BeforeTheHostRuns_WithoutSites_OrWhereAnotherHostPrepares()
    {
        Build(started: false);
        Assert.That(await New().PrepareAsync([Site], false), Is.True, "the boot itself prepares every site");
        Build();
        Assert.That(await New().PrepareAsync([], false), Is.True);
        Assert.That(await New(provision: false).PrepareAsync([Site], false), Is.True);

        Assert.That(_ran, Is.Empty);
        await _lock.DidNotReceiveWithAnyArgs().AcquireAsync(default);
    }

    [Test]
    public void NullArguments_Throw()
    {
        Build();
        Assert.That(() => new SitePreparer(null!, Options.Create(new TenancyOptions())), Throws.ArgumentNullException);
        Assert.That(() => new SitePreparer(_provider, null!), Throws.ArgumentNullException);
        Assert.That(() => New().PrepareAsync(null!, false), Throws.ArgumentNullException);
    }
}
