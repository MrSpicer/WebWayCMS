using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class TenantProvisionerTests
{
    private static readonly Guid Site = Guid.NewGuid();

    private ServiceProvider _provider = null!;
    private ITenantDatabase _database = null!;
    private ITenantConnectionResolver _connections = null!;
    private ITenantDataProtection _keys = null!;
    private ITenantMirror _mirror = null!;
    private ISiteRegistry _sites = null!;
    private ISitePreparer _preparer = null!;

    [SetUp]
    public void SetUp()
    {
        var db = Guid.NewGuid().ToString();
        _provider = new ServiceCollection().AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(db)).BuildServiceProvider();
        _database = Substitute.For<ITenantDatabase>();
        _connections = Substitute.For<ITenantConnectionResolver>();
        _connections.ResolveAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns("Host=t");
        _keys = Substitute.For<ITenantDataProtection>();
        _mirror = Substitute.For<ITenantMirror>();
        _sites = Substitute.For<ISiteRegistry>();
        _sites.SiteIdsOfTenant(Arg.Any<Guid>()).Returns([Site]);
        _preparer = Substitute.For<ISitePreparer>();
        _preparer.PrepareAsync(default!, default, default).ReturnsForAnyArgs(true);
    }

    [TearDown]
    public void TearDown() => _provider.Dispose();

    private TenantProvisioner New(bool provision = true)
        => new(_provider.GetRequiredService<IServiceScopeFactory>(), _database, _connections, _keys, _mirror, _sites, _preparer,
            Options.Create(new TenancyOptions { Provision = provision }));

    private async Task<Guid> TenantAsync(TenantState state, string? connection = "protected")
    {
        await using var catalog = _provider.CreateScope().ServiceProvider.GetRequiredService<CatalogDbContext>();
        var tenant = new TenantDTO { Id = Guid.NewGuid(), Name = "T", ConnectionString = connection, State = state };
        catalog.Tenants.Add(tenant);
        await catalog.SaveChangesAsync();
        return tenant.Id;
    }

    private TenantState StateOf(Guid id)
        => _provider.CreateScope().ServiceProvider.GetRequiredService<CatalogDbContext>().Tenants.AsNoTracking().Single(t => t.Id == id).State;

    [Test]
    public void NullArguments_Throw()
    {
        var scopes = _provider.GetRequiredService<IServiceScopeFactory>();
        var options = Options.Create(new TenancyOptions());
        Assert.Multiple(() =>
        {
            Assert.That(() => new TenantProvisioner(null!, _database, _connections, _keys, _mirror, _sites, _preparer, options), Throws.ArgumentNullException);
            Assert.That(() => new TenantProvisioner(scopes, null!, _connections, _keys, _mirror, _sites, _preparer, options), Throws.ArgumentNullException);
            Assert.That(() => new TenantProvisioner(scopes, _database, null!, _keys, _mirror, _sites, _preparer, options), Throws.ArgumentNullException);
            Assert.That(() => new TenantProvisioner(scopes, _database, _connections, null!, _mirror, _sites, _preparer, options), Throws.ArgumentNullException);
            Assert.That(() => new TenantProvisioner(scopes, _database, _connections, _keys, null!, _sites, _preparer, options), Throws.ArgumentNullException);
            Assert.That(() => new TenantProvisioner(scopes, _database, _connections, _keys, _mirror, null!, _preparer, options), Throws.ArgumentNullException);
            Assert.That(() => new TenantProvisioner(scopes, _database, _connections, _keys, _mirror, _sites, null!, options), Throws.ArgumentNullException);
            Assert.That(() => new TenantProvisioner(scopes, _database, _connections, _keys, _mirror, _sites, _preparer, null!), Throws.ArgumentNullException);
        });
    }

    [TestCase(TenantState.Provisioning, TenantState.Active)]
    [TestCase(TenantState.Unavailable, TenantState.Active)]
    [TestCase(TenantState.Active, TenantState.Active)]
    [TestCase(TenantState.Disabled, TenantState.Disabled)]
    public async Task Provision_Succeeds_InOrder_AndPreparesItsSites(TenantState before, TenantState after)
    {
        var tenant = await TenantAsync(before);

        Assert.That(await New().ProvisionAsync(tenant), Is.True);

        Assert.That(StateOf(tenant), Is.EqualTo(after));
        Received.InOrder(() =>
        {
            _connections.Invalidate(tenant);
            _database.MigrateAsync(tenant, Arg.Any<CancellationToken>());
            _keys.EnsureKeyRingAsync(tenant, "Host=t", Arg.Any<CancellationToken>());
            _mirror.MirrorAsync(tenant, Arg.Any<CancellationToken>());
            _preparer.PrepareAsync(Arg.Is<IReadOnlyCollection<Guid>>(s => s.Single() == Site), true, Arg.Any<CancellationToken>());
        });
    }

    [TestCase(TenantState.Active, TenantState.Unavailable)]
    [TestCase(TenantState.Provisioning, TenantState.Unavailable)]
    [TestCase(TenantState.Disabled, TenantState.Disabled)]
    public async Task Provision_Fails_TheTenantIsUnavailable(TenantState before, TenantState after)
    {
        var tenant = await TenantAsync(before);
        _database.MigrateAsync(tenant, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("down"));

        Assert.That(await New().ProvisionAsync(tenant), Is.False);

        Assert.That(StateOf(tenant), Is.EqualTo(after));
        await _preparer.DidNotReceiveWithAnyArgs().PrepareAsync(default!, default, default);
    }

    [Test]
    public async Task Provision_OnAHostThatPreparesNothing_LeavesTheTenant()
    {
        var tenant = await TenantAsync(TenantState.Provisioning);

        Assert.That(await New(provision: false).ProvisionAsync(tenant), Is.False);

        Assert.That(StateOf(tenant), Is.EqualTo(TenantState.Provisioning));
        await _database.DidNotReceiveWithAnyArgs().MigrateAsync(default, default);
    }

    [Test]
    public async Task MarkUnavailable_TheCatalogIsDown_IsOnlyLogged()
    {
        var provisioner = New();
        await _provider.DisposeAsync();

        Assert.That(() => provisioner.MarkUnavailableAsync(Guid.NewGuid()), Throws.Nothing);
    }

    [Test]
    public async Task Reconcile_MarksTheDisabledAgain()
    {
        var disabled = await TenantAsync(TenantState.Disabled);
        await TenantAsync(TenantState.Disabled, connection: null);
        await TenantAsync(TenantState.Active);

        await New().ReconcileAsync();

        Assert.That(_mirror.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(ITenantMirror.TryMarkDisabledAsync))
            .Select(c => (Guid)c.GetArguments()[0]!), Is.EqualTo(new[] { disabled }));
    }

    [Test]
    public async Task Reconcile_MirrorsTheActive_AndTriesTheOthersAgain()
    {
        var active = await TenantAsync(TenantState.Active);
        var down = await TenantAsync(TenantState.Unavailable);
        var created = await TenantAsync(TenantState.Provisioning);
        await TenantAsync(TenantState.Disabled);
        await TenantAsync(TenantState.Active, connection: null);

        await New().ReconcileAsync();

        Assert.That(_database.ReceivedCalls().Select(c => (Guid)c.GetArguments()[0]!), Is.EquivalentTo(new[] { down, created }));
        await _mirror.Received(1).TryMirrorAsync(active, Arg.Any<CancellationToken>());
        Assert.That((StateOf(down), StateOf(created)), Is.EqualTo((TenantState.Active, TenantState.Active)));

        _database.ClearReceivedCalls();
        await New().ProvisionActiveAsync();
        Assert.That(_database.ReceivedCalls().Select(c => (Guid)c.GetArguments()[0]!), Is.EquivalentTo(new[] { active, down, created }));
    }
}
