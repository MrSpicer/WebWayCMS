using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Host.Tests.Lifecycle;

[TestFixture]
public class WebWayCmsBuilderLifecycleTests
{
    private static (WebWayCmsBuilder Builder, ServiceCollection Services) NewBuilder()
    {
        var services = new ServiceCollection();
        return (new WebWayCmsBuilder(services, new ConfigurationBuilder().Build()), services);
    }

    [Test]
    public void AddLifecycleGuard_RegistersItScoped_Once_AndChains()
    {
        var (builder, services) = NewBuilder();

        var returned = builder.AddLifecycleGuard<TestLifecycleGuard>().AddLifecycleGuard<TestLifecycleGuard>();

        var descriptor = services.Single(d => d.ServiceType == typeof(IContentLifecycleGuard));
        Assert.Multiple(() =>
        {
            Assert.That(returned, Is.SameAs(builder));
            Assert.That(descriptor.ImplementationType, Is.EqualTo(typeof(TestLifecycleGuard)));
            Assert.That(descriptor.Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
        });
    }

    [Test]
    public void AddAuthorizationGuard_RegistersItScoped_Once_AndChains()
    {
        var (builder, services) = NewBuilder();

        var returned = builder.AddAuthorizationGuard<TestAuthorizationGuard>().AddAuthorizationGuard<TestAuthorizationGuard>();

        var descriptor = services.Single(d => d.ServiceType == typeof(IContentAuthorizationGuard));
        Assert.Multiple(() =>
        {
            Assert.That(returned, Is.SameAs(builder));
            Assert.That(descriptor.ImplementationType, Is.EqualTo(typeof(TestAuthorizationGuard)));
            Assert.That(descriptor.Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
        });
    }

    [Test]
    public void AddLifecycleHandler_RegistersItScoped_Once_AndChains()
    {
        var (builder, services) = NewBuilder();

        var returned = builder.AddLifecycleHandler<TestLifecycleHandler>().AddLifecycleHandler<TestLifecycleHandler>();

        var descriptor = services.Single(d => d.ServiceType == typeof(IContentLifecycleHandler));
        Assert.Multiple(() =>
        {
            Assert.That(returned, Is.SameAs(builder));
            Assert.That(descriptor.ImplementationType, Is.EqualTo(typeof(TestLifecycleHandler)));
            Assert.That(descriptor.Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
        });
    }

    [Test]
    public void AddAccessChangeHandler_RegistersItScoped_Once_AndChains()
    {
        var (builder, services) = NewBuilder();

        var returned = builder.AddAccessChangeHandler<TestAccessChangeHandler>().AddAccessChangeHandler<TestAccessChangeHandler>();

        var descriptor = services.Single(d => d.ServiceType == typeof(IAccessChangeHandler));
        Assert.Multiple(() =>
        {
            Assert.That(returned, Is.SameAs(builder));
            Assert.That(descriptor.ImplementationType, Is.EqualTo(typeof(TestAccessChangeHandler)));
            Assert.That(descriptor.Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
        });
    }
}
