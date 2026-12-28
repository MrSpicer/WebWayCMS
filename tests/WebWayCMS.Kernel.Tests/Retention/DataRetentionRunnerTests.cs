using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Retention;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Retention;

namespace WebWayCMS.Kernel.Tests.Retention;

/// <summary>Each rule with a limit runs as the system, per site or once, under the provisioning lock; a failure is skipped.</summary>
[TestFixture]
public class DataRetentionRunnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _siteA = Guid.NewGuid();
    private readonly Guid _siteB = Guid.NewGuid();

    private ServiceProvider _services = null!;
    private IProvisioningLock _lock = null!;
    private ISiteRegistry _sites = null!;

    [SetUp]
    public void SetUp()
    {
        _lock = Substitute.For<IProvisioningLock>();
        _lock.AcquireAsync(Arg.Any<CancellationToken>()).Returns(Substitute.For<IAsyncDisposable>());
        _services = new ServiceCollection().AddScoped(_ => _lock).BuildServiceProvider();
        _sites = Substitute.For<ISiteRegistry>();
        _sites.SiteIds.Returns([_siteA, _siteB]);
    }

    [TearDown]
    public void TearDown() => _services.Dispose();

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>A rule that records the site, the system flag and the cutoff of each run.</summary>
    private sealed class RecordingRule(string key, int defaultDays, bool perSite, Func<int>? result = null) : IDataRetentionRule
    {
        public List<(Guid? Site, bool System, DateTime Cutoff)> Runs { get; } = [];

        public string Key => key;

        public int DefaultDays => defaultDays;

        public bool PerSite => perSite;

        public Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default)
        {
            Runs.Add((new SiteScope().SiteId, SystemActorScope.IsActive, cutoffUtc));
            return Task.FromResult(result?.Invoke() ?? 1);
        }
    }

    private DataRetentionRunner Runner(IEnumerable<IDataRetentionRule> rules, DataRetentionOptions? options = null, ISiteRegistry? sites = null, IServiceProvider? services = null)
        => new((services ?? _services).GetRequiredService<IServiceScopeFactory>(), rules, Options.Create(options ?? new DataRetentionOptions()),
            sites, new FixedTime(Now));

    [Test]
    public async Task RunOnceAsync_RunsPerSiteRulesInEverySite_AndOthersOnceWithNoSite_AsTheSystem()
    {
        var bin = new RecordingRule("RecycleBin", 30, perSite: true);
        var logs = new RecordingRule("Logs", 30, perSite: false);
        var options = new DataRetentionOptions();
        options.Days["logs"] = 7;

        var removed = await Runner([bin, logs], options, _sites).RunOnceAsync();

        Assert.Multiple(async () =>
        {
            Assert.That(removed, Is.EqualTo(3));
            Assert.That(bin.Runs, Is.EqualTo(new[] { ((Guid?)_siteA, true, Now.UtcDateTime.AddDays(-30)), (_siteB, true, Now.UtcDateTime.AddDays(-30)) }));
            Assert.That(logs.Runs, Is.EqualTo(new[] { ((Guid?)null, true, Now.UtcDateTime.AddDays(-7)) }));
            Assert.That(SystemActorScope.IsActive, Is.False);
            await _lock.Received(1).AcquireAsync(Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task RunOnceAsync_KeepForever_RunsNothing_AndTakesNoLock()
    {
        var bin = new RecordingRule("RecycleBin", 30, perSite: true);
        var options = new DataRetentionOptions();
        options.Days["RecycleBin"] = 0;

        Assert.That(await Runner([bin, new RecordingRule("Logs", 0, perSite: false)], options, _sites).RunOnceAsync(), Is.Zero);
        Assert.That(bin.Runs, Is.Empty);
        await _lock.DidNotReceive().AcquireAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunOnceAsync_WithoutSitesOrLock_RunsInTheCurrentSite()
    {
        var bin = new RecordingRule("RecycleBin", 30, perSite: true, () => 0);
        using var bare = new ServiceCollection().BuildServiceProvider();
        var site = Guid.NewGuid();

        using (new SiteScope().Use(site))
            await Runner([bin], services: bare).RunOnceAsync();

        Assert.That(bin.Runs.Single().Site, Is.EqualTo(site));
    }

    [Test]
    public async Task RunOnceAsync_AFailingRule_IsSkipped_TheOthersRun()
    {
        var failing = new RecordingRule("Broken", 30, perSite: false, () => throw new InvalidOperationException("db down"));
        var bin = new RecordingRule("RecycleBin", 30, perSite: true);

        var removed = await Runner([failing, bin], sites: _sites).RunOnceAsync();

        Assert.Multiple(() =>
        {
            Assert.That(removed, Is.EqualTo(2));
            Assert.That(failing.Runs, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void RunOnceAsync_Cancelled_Throws()
    {
        using var cts = new CancellationTokenSource();
        var cancelling = new RecordingRule("Cancel", 30, perSite: false, () =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        Assert.That(async () => await Runner([cancelling]).RunOnceAsync(cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void Ctor_NullArguments_Throw()
    {
        var scopes = _services.GetRequiredService<IServiceScopeFactory>();
        var options = Options.Create(new DataRetentionOptions());
        Assert.Multiple(() =>
        {
            Assert.That(() => new DataRetentionRunner(null!, [], options), Throws.ArgumentNullException);
            Assert.That(() => new DataRetentionRunner(scopes, null!, options), Throws.ArgumentNullException);
            Assert.That(() => new DataRetentionRunner(scopes, [], null!), Throws.ArgumentNullException);
            Assert.That(() => new DataRetentionRunner(scopes, [], options), Throws.Nothing);
        });
    }

    [Test]
    public async Task RunOnceAsync_RunsPerSiteRulesOnlyInTheSitesTheHostServes()
    {
        var bin = new RecordingRule("RecycleBin", 30, perSite: true);
        var runner = new DataRetentionRunner(_services.GetRequiredService<IServiceScopeFactory>(), [bin], Options.Create(new DataRetentionOptions()),
            _sites, new FixedTime(Now), Options.Create(new TenancyOptions { Served = [_siteB.ToString()] }));

        await runner.RunOnceAsync();

        Assert.That(bin.Runs.Select(r => r.Site), Is.EqualTo(new Guid?[] { _siteB }));
    }

    private sealed class TenantRule : IDataRetentionRule
    {
        public List<(Guid? Tenant, Guid? Site)> Runs { get; } = [];

        public string Key => "Logs";

        public int DefaultDays => 30;

        public bool PerSite => false;

        public bool PerTenant => true;

        public Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default)
        {
            Runs.Add((TenantOverrideScope.TenantId, new SiteScope().SiteId));
            return Runs.Count == 1 ? throw new InvalidOperationException("db down") : Task.FromResult(1);
        }
    }

    [Test]
    public async Task RunOnceAsync_RunsPerTenantRulesInTheMainDatabaseAndEachServedTenants_AFailureSkipsOnlyItsOwn()
    {
        var (served, other) = (Guid.NewGuid(), Guid.NewGuid());
        _sites.TenantIds.Returns([TenantDefaults.DefaultTenantId, served, other]);
        var logs = new TenantRule();
        var runner = new DataRetentionRunner(_services.GetRequiredService<IServiceScopeFactory>(), [logs], Options.Create(new DataRetentionOptions()),
            _sites, new FixedTime(Now), Options.Create(new TenancyOptions { Served = [served.ToString()] }));

        var removed = await runner.RunOnceAsync();

        Assert.Multiple(() =>
        {
            Assert.That(logs.Runs, Is.EqualTo(new[] { ((Guid?)TenantDefaults.DefaultTenantId, (Guid?)null), (served, null) }));
            Assert.That(removed, Is.EqualTo(1));
            Assert.That(TenantOverrideScope.TenantId, Is.Null);
        });
    }

    [Test]
    public async Task RunOnceAsync_PerTenantRuleWithoutSites_RunsInTheMainDatabase()
    {
        var logs = new TenantRule();

        await Runner([logs]).RunOnceAsync();

        Assert.That(logs.Runs, Is.EqualTo(new[] { ((Guid?)TenantDefaults.DefaultTenantId, (Guid?)null) }));
    }
}
