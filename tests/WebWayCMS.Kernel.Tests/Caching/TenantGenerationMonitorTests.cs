using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Caching;
using WebWayCMS.Data.Services.Caching;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Host.Tests.Caching;

/// <summary>The stamps of a host with several tenants.</summary>
[TestFixture]
public class TenantGenerationMonitorTests
{
    private static readonly Guid Slow = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();

    private CmsCacheGeneration _generation = null!;
    private ISiteRegistry _sites = null!;
    private ICacheGenerationStore _store = null!;
    private ICatalogGenerationStore _catalog = null!;
    private List<Guid?> _read = null!;

    [SetUp]
    public void SetUp()
    {
        _read = [];
        _generation = new CmsCacheGeneration();
        _sites = Substitute.For<ISiteRegistry>();
        _sites.DefaultTenantId.Returns(TenantDefaults.DefaultTenantId);
        _sites.TenantIds.Returns([TenantDefaults.DefaultTenantId, Slow, Tenant]);
        _catalog = Substitute.For<ICatalogGenerationStore>();
        _store = Substitute.For<ICacheGenerationStore>();
        _store.ReadAsync(Arg.Any<CancellationToken>()).Returns(call =>
        {
            var tenant = TenantOverrideScope.TenantId;
            lock (_read)
                _read.Add(tenant);
            return tenant == Slow ? WaitAsync(call.Arg<CancellationToken>()) : Task.FromResult(tenant == Tenant ? 7L : 3L);
        });
    }

    private static async Task<long> WaitAsync(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return 0;
    }

    private async Task RunUntilAsync(Func<bool> done, TenancyOptions? tenancy = null)
    {
        using var monitor = new CacheGenerationMonitor(_generation, _store,
            Options.Create(new CacheOptions { GenerationPollInterval = TimeSpan.FromMilliseconds(10) }), _sites, _catalog,
            tenancy == null ? null : Options.Create(tenancy));
        await monitor.StartAsync(default);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!done() && DateTime.UtcNow < until)
            await Task.Delay(5);
        await monitor.StopAsync(default);
        Assert.That(done(), Is.True, "not within 10 seconds");
    }

    private int Reads(Guid? tenant)
    {
        lock (_read)
            return _read.Count(t => t == tenant);
    }

    [Test]
    public async Task ASlowTenant_HoldsUpNobody_AndIsAskedOnce()
    {
        _catalog.ReadAsync(Arg.Any<CancellationToken>()).Returns(5L);
        var catalogChanges = 0;
        _generation.CatalogChanged += () => catalogChanges++;

        await RunUntilAsync(() => Reads(Tenant) >= 3 && Reads(null) >= 3);

        Assert.Multiple(() =>
        {
            Assert.That(Reads(Slow), Is.EqualTo(1));
            Assert.That(_generation.CurrentFor(Tenant), Is.EqualTo(7));
            Assert.That(_generation.Current, Is.EqualTo(3));
            Assert.That(catalogChanges, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ATenantThatFails_IsAskedAgain()
    {
        _sites.TenantIds.Returns([Tenant]);
        var calls = 0;
        _store.ReadAsync(Arg.Any<CancellationToken>()).Returns(_ => TenantOverrideScope.TenantId != Tenant ? Task.FromResult(1L)
            : ++calls == 1 ? Task.FromException<long>(new InvalidOperationException("down")) : Task.FromResult(9L));

        await RunUntilAsync(() => _generation.CurrentFor(Tenant) == 9);
    }

    [Test]
    public async Task AnIsolatedHost_AsksOnlyItsTenants()
    {
        _sites.TenantIds.Returns([Tenant]);
        _sites.DefaultTenantId.Returns(Tenant);

        await RunUntilAsync(() => _generation.Current == 7, new TenancyOptions { Mode = "Isolated" });

        Assert.That(Reads(null), Is.Zero);
    }
}
