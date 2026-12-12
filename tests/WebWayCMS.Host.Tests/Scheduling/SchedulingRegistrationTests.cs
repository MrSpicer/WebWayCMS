using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Data.Services.Scheduling;
using WebWayCMS.Scheduling;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Scheduling;

[TestFixture]
public class SchedulingRegistrationTests
{
    private static ServiceCollection Register(params (string Key, string Value)[] settings)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value))
            .Build();
        var services = new ServiceCollection();
        CmsSchedulingRegistration.ConfigureScheduling(services, config);
        return services;
    }

    private static bool HasHostedService(IServiceCollection services)
        => services.Any(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(ScheduledPublishingService));

    [Test]
    public void ConfigureScheduling_Default_RegistersTheReads_TheRunner_AndTheService()
    {
        var services = Register();

        Assert.Multiple(() =>
        {
            Assert.That(services.Single(d => d.ServiceType == typeof(IContentScheduleStore)).Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
            Assert.That(services.Single(d => d.ServiceType == typeof(IContentScheduleLookup)).Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
            Assert.That(services.Single(d => d.ServiceType == typeof(IScheduledPublishingRunner)).Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
            Assert.That(HasHostedService(services), Is.True);
        });
    }

    [Test]
    public void ConfigureScheduling_Disabled_RegistersNoService()
        => Assert.That(HasHostedService(Register(("Scheduling:Enabled", "false"))), Is.False);

    [Test]
    public void ConfigureScheduling_BindsAndValidatesTheOptions()
    {
        using var ok = Register(("Scheduling:PollInterval", "00:00:30")).BuildServiceProvider();
        using var bad = Register(("Scheduling:PollInterval", "00:00:01")).BuildServiceProvider();

        Assert.Multiple(() =>
        {
            Assert.That(ok.GetRequiredService<IOptions<ScheduledPublishingOptions>>().Value.PollInterval, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(() => bad.GetRequiredService<IOptions<ScheduledPublishingOptions>>().Value, Throws.TypeOf<OptionsValidationException>());
        });
    }
}
