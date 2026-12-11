using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;
using WebWayCMS.Logging;

namespace WebWayCMS.Host.Tests.Logging;

[TestFixture]
public class DatabaseLoggingRegistrationTests
{
    private static IServiceProvider Build(params (string Key, string? Value)[] settings)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=u;Password=p",
        };
        foreach (var (key, value) in settings)
            values[key] = value;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWebWayCmsRendering(config);
        return services.BuildServiceProvider();
    }

    [Test]
    public void Enabled_RegistersStoreQueueAndFlushService()
    {
        var sp = Build();
        using var scope = sp.CreateScope();
        Assert.Multiple(() =>
        {
            Assert.That(scope.ServiceProvider.GetService<ILogEntryStore>(), Is.InstanceOf<EfLogEntryStore>());
            Assert.That(sp.GetService<ILogEntryQueue>(), Is.SameAs(sp.GetService<LogEntryQueue>()));
            Assert.That(sp.GetServices<IHostedService>().OfType<LogEntryFlushService>(), Has.Exactly(1).Items);
        });
    }

    [Test]
    public void Disabled_KeepsTheStoreForReading_ButNoQueueOrWriter()
    {
        var sp = Build(("DatabaseLogging:Enabled", "false"));
        using var scope = sp.CreateScope();
        Assert.Multiple(() =>
        {
            Assert.That(scope.ServiceProvider.GetService<ILogEntryStore>(), Is.Not.Null);
            Assert.That(sp.GetService<ILogEntryQueue>(), Is.Null);
            Assert.That(sp.GetServices<IHostedService>().OfType<LogEntryFlushService>(), Is.Empty);
        });
    }

    [Test]
    public void InvalidSection_FailsValidation()
    {
        var sp = Build(("DatabaseLogging:BatchSize", "0"));
        Assert.That(() => sp.GetRequiredService<IOptions<DatabaseLoggingOptions>>().Value,
            Throws.InstanceOf<OptionsValidationException>());
    }

    [Test]
    public void BoundSection_ReachesTheOptions()
    {
        var sp = Build(("DatabaseLogging:MinimumLevel", "Error"), ("DatabaseLogging:FlushInterval", "00:00:05"));
        var options = sp.GetRequiredService<IOptions<DatabaseLoggingOptions>>().Value;
        Assert.Multiple(() =>
        {
            Assert.That(options.MinimumLevel, Is.EqualTo(Microsoft.Extensions.Logging.LogLevel.Error));
            Assert.That(options.FlushInterval, Is.EqualTo(TimeSpan.FromSeconds(5)));
        });
    }

    [Test]
    public void UseCmsSerilog_FeedsTheQueue()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=u;Password=p",
        });
        builder.Host.UseCmsSerilog();
        builder.Services.AddWebWayCmsRendering(builder.Configuration);
        using var app = builder.Build();

        var logger = app.Services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>().CreateLogger("Test");
        Microsoft.Extensions.Logging.LoggerExtensions.LogError(logger, "database logging check");

        var queue = app.Services.GetRequiredService<LogEntryQueue>();
        var messages = new List<string>();
        while (queue.Reader.TryRead(out var entry))
            messages.Add(entry.Message);
        Assert.That(messages, Does.Contain("database logging check"));
    }
}
