using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

/// <summary>Boot work per site: one tenant's failure must not reach the host or another tenant.</summary>
[TestFixture]
public class CmsSiteBootTests
{
    private static readonly Guid Main = Guid.NewGuid();
    private static readonly Guid BrokenOne = Guid.NewGuid();
    private static readonly Guid BrokenTwo = Guid.NewGuid();
    private static readonly Guid Healthy = Guid.NewGuid();
    private static readonly Guid Broken = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private ISiteRegistry _sites = null!;
    private ITenantProvisioner _provisioner = null!;
    private List<Guid> _active = null!;
    private List<Guid?> _ran = null!;
    private List<Exception> _failures = null!;
    private WebApplication _app = null!;

    [SetUp]
    public void SetUp()
    {
        _active = [TenantDefaults.DefaultTenantId, Broken, Other];
        _ran = [];
        _failures = [];
        _sites = Substitute.For<ISiteRegistry>();
        _sites.SiteIds.Returns([Main, BrokenOne, BrokenTwo, Healthy]);
        _sites.TenantIds.Returns(_ => _active);
        _sites.TenantOfSite(Main).Returns(TenantDefaults.DefaultTenantId);
        _sites.TenantOfSite(BrokenOne).Returns(Broken);
        _sites.TenantOfSite(BrokenTwo).Returns(Broken);
        _sites.TenantOfSite(Healthy).Returns(Other);
        _provisioner = Substitute.For<ITenantProvisioner>();
        _provisioner.When(p => p.MarkUnavailableAsync(Broken, Arg.Any<CancellationToken>())).Do(_ => _active.Remove(Broken));

        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(_sites).AddSingleton<ISiteScope>(new SiteScope()).AddSingleton(_provisioner);
        _app = builder.Build();
    }

    [TearDown]
    public async Task TearDown() => await _app.DisposeAsync();

    private void Boot(bool throwOnError, Guid? failing)
        => _app.ForEachSite(throwOnError, _failures.Add, _ =>
        {
            var site = new SiteScope().SiteId;
            _ran.Add(site);
            if (site == failing)
                throw new InvalidOperationException("down");
        });

    [Test]
    public void ForEachSite_AnotherTenantFails_MarksItUnavailableAndGoesOn()
    {
        Boot(throwOnError: true, BrokenOne);

        Assert.That(_ran, Is.EqualTo(new Guid?[] { Main, BrokenOne, Healthy }), "the broken tenant's other site is skipped");
        Assert.That(_failures, Has.Count.EqualTo(1));
        _provisioner.Received(1).MarkUnavailableAsync(Broken, Arg.Any<CancellationToken>());
    }

    [Test]
    public void ForEachSite_TheDefaultTenantFails_StopsTheBoot()
    {
        Assert.That(() => Boot(throwOnError: true, Main), Throws.InvalidOperationException);

        Assert.That(_ran, Is.EqualTo(new Guid?[] { Main }));
        _provisioner.DidNotReceiveWithAnyArgs().MarkUnavailableAsync(default, default);
    }

    [Test]
    public void ForEachSite_InactiveTenant_IsSkipped()
    {
        _active.Remove(Broken);

        Boot(throwOnError: true, BrokenOne);

        Assert.That(_ran, Is.EqualTo(new Guid?[] { Main, Healthy }));
        Assert.That(_failures, Is.Empty);
    }

    [Test]
    public void ForEachSite_ErrorsAreTolerated_NoTenantIsTakenOutOfService()
    {
        Boot(throwOnError: false, BrokenOne);

        Assert.That(_ran, Is.EqualTo(new Guid?[] { Main, BrokenOne, BrokenTwo, Healthy }));
        _provisioner.DidNotReceiveWithAnyArgs().MarkUnavailableAsync(default, default);
    }

    [Test]
    public void ForEachSite_TheHostIsStopping_DoesNotBlameTheTenant()
    {
        _app.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

        Assert.That(() => Boot(throwOnError: true, BrokenOne), Throws.InvalidOperationException);

        _provisioner.DidNotReceiveWithAnyArgs().MarkUnavailableAsync(default, default);
    }

    [Test]
    public void Only_RunsTheGivenSites_AndNothingOfTheInstallation()
    {
        var installation = false;
        using (var subset = CmsSiteBoot.Only([BrokenOne, Healthy]))
        {
            Boot(throwOnError: false, BrokenOne);
            _app.RunWithNoSite(true, _failures.Add, _ => installation = true);

            Assert.That(_ran, Is.EqualTo(new Guid?[] { BrokenOne, Healthy }));
            Assert.That((subset.Failures, installation), Is.EqualTo((1, false)));
        }

        _app.RunWithNoSite(true, _failures.Add, _ => installation = true);
        Assert.That(installation, Is.True, "only until it is disposed");
    }

    [Test]
    public void Only_NoneOfTheSitesExists_RunsNothing()
    {
        using var subset = CmsSiteBoot.Only([Guid.NewGuid()]);

        Boot(throwOnError: true, null);

        Assert.That(_ran, Is.Empty);
    }

    [Test]
    public async Task ForEachSite_RunsOnlyTheSitesTheHostServes_ButANamedSubsetAlways()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(_sites).AddSingleton<ISiteScope>(new SiteScope()).AddSingleton(_provisioner)
            .Configure<TenancyOptions>(o => o.Served = [Broken.ToString(), Healthy.ToString()]);
        await _app.DisposeAsync();
        _app = builder.Build();

        Boot(throwOnError: true, failing: null);
        Assert.That(_ran, Is.EqualTo(new Guid?[] { BrokenOne, BrokenTwo, Healthy }));

        _ran.Clear();
        using (CmsSiteBoot.Only([Main]))
            Boot(throwOnError: true, failing: null);
        Assert.That(_ran, Is.EqualTo(new Guid?[] { Main }));
    }
}
