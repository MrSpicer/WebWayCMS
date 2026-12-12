using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Registrations;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class RegistryCacheTests
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(1);

    private IServiceScopeFactory _scopeFactory = null!;
    private ManualTimeProvider _time = null!;
    private int _loads;
    private Func<CancellationToken, Task<List<string>>> _loader = null!;

    [SetUp]
    public void SetUp()
    {
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(Substitute.For<IServiceProvider>());
        _scopeFactory = Substitute.For<IServiceScopeFactory>();
        _scopeFactory.CreateScope().Returns(scope);
        _time = new ManualTimeProvider();
        _loads = 0;
        _loader = _ => Task.FromResult(new List<string> { "v" + ++_loads });
    }

    private RegistryCache<List<string>> NewCache(Func<List<string>, bool>? isUsable = null)
        => new("test", _scopeFactory, (_, ct) => _loader(ct), [], Ttl, isUsable, _time);

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new RegistryCache<List<string>>(null!, _scopeFactory, (_, _) => Task.FromResult(new List<string>()), [], Ttl),
                Throws.ArgumentNullException);
            Assert.That(() => new RegistryCache<List<string>>("t", null!, (_, _) => Task.FromResult(new List<string>()), [], Ttl),
                Throws.ArgumentNullException);
            Assert.That(() => new RegistryCache<List<string>>("t", _scopeFactory, null!, [], Ttl),
                Throws.ArgumentNullException);
            Assert.That(() => new RegistryCache<List<string>>("t", _scopeFactory, (_, _) => Task.FromResult(new List<string>()), null!, Ttl),
                Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Constructor_DefaultClock_LoadsOnce()
    {
        var cache = new RegistryCache<List<string>>("t", _scopeFactory, (_, ct) => _loader(ct), [], Ttl);

        cache.Get();
        cache.Get();

        Assert.That(_loads, Is.EqualTo(1));
    }

    [Test]
    public async Task GetAsync_LoadsOnceWithinTheTimeToLive_ThenReloads()
    {
        var cache = NewCache();

        Assert.That(await cache.GetAsync(), Is.EqualTo(new[] { "v1" }));
        Assert.That(await cache.GetAsync(), Is.EqualTo(new[] { "v1" }));

        _time.Advance(Ttl);

        Assert.That(await cache.GetAsync(), Is.EqualTo(new[] { "v2" }));
    }

    [Test]
    public async Task Get_SharesTheSnapshotWithGetAsync()
    {
        var cache = NewCache();

        Assert.That(cache.Get(), Is.EqualTo(new[] { "v1" }));
        Assert.That(await cache.GetAsync(), Is.EqualTo(new[] { "v1" }));

        cache.Invalidate();

        Assert.That(cache.Get(), Is.EqualTo(new[] { "v2" }));
        Assert.That(_loads, Is.EqualTo(2));
    }

    [Test]
    public async Task GetAsync_ConcurrentCallers_ShareOneLoad()
    {
        var release = new TaskCompletionSource();
        _loader = async _ =>
        {
            await release.Task;
            return ["v" + ++_loads];
        };
        var cache = NewCache();

        var first = cache.GetAsync();
        var second = cache.GetAsync();
        release.SetResult();

        Assert.That(await first, Is.EqualTo(new[] { "v1" }));
        Assert.That(await second, Is.EqualTo(new[] { "v1" }));
        Assert.That(_loads, Is.EqualTo(1));
    }

    [Test]
    public async Task Invalidate_DuringALoad_LeavesThatLoadStale()
    {
        var release = new TaskCompletionSource();
        var cache = NewCache();
        _loader = async _ =>
        {
            await release.Task;
            return ["v" + ++_loads];
        };

        var loading = cache.GetAsync();
        cache.Invalidate();
        release.SetResult();
        Assert.That(await loading, Is.EqualTo(new[] { "v1" }));

        _loader = _ => Task.FromResult(new List<string> { "v" + ++_loads });
        Assert.That(await cache.GetAsync(), Is.EqualTo(new[] { "v2" }));
    }

    [Test]
    public async Task GetAsync_UnusableSnapshot_IsNeverFresh()
    {
        _loader = _ => { _loads++; return Task.FromResult(new List<string>()); };
        var cache = NewCache(list => list.Count > 0);

        await cache.GetAsync();
        await cache.GetAsync();

        Assert.That(_loads, Is.EqualTo(2));
    }

    [Test]
    public async Task GetAsync_FailedLoad_ServesTheLastGoodSnapshot_AndRetries()
    {
        var cache = NewCache();
        await cache.GetAsync();

        _loader = _ => throw new InvalidOperationException("db down");
        cache.Invalidate();
        Assert.That(await cache.GetAsync(), Is.EqualTo(new[] { "v1" }));

        _loader = _ => Task.FromResult(new List<string> { "v" + ++_loads });
        Assert.That(await cache.GetAsync(), Is.EqualTo(new[] { "v2" }));
    }

    [Test]
    public async Task GetAsync_FailedFirstLoad_ServesTheEmptyValue()
    {
        _loader = _ => throw new InvalidOperationException("db down");

        Assert.That(await NewCache().GetAsync(), Is.Empty);
    }

    [Test]
    public void GetAsync_CanceledByTheCaller_Throws()
    {
        using var cts = new CancellationTokenSource();
        _loader = ct =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new List<string>());
        };

        Assert.That(async () => await NewCache().GetAsync(cts.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public void GetAsync_CanceledByTheLoaderItself_IsAFailedLoad()
    {
        _loader = _ => throw new OperationCanceledException();

        Assert.That(async () => await NewCache().GetAsync(), Throws.Nothing);
    }
}
