using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests.Startup;

[TestFixture]
public class CmsWidgetRegistrationSyncTests
{
    private static readonly Serilog.ILogger Logger = Substitute.For<Serilog.ILogger>();

    private static ContentZoneComponentAttribute Attribute(Type? configurationType, bool supportsList = false)
        => new() { ConfigurationType = configurationType, SupportsList = supportsList };

    [Test]
    public void Sync_RowMatchesCode_ReturnsFalseAndLeavesTheRow()
    {
        var row = new WidgetRegistrationDTO
        {
            ConfigurationTypeName = typeof(SyncTestConfiguration).FullName,
            PropertyDefinitionsJson = "kept",
            SupportsList = true,
        };

        var changed = CmsWidgetRegistrationSeeder.Sync(row, "SyncTest", Attribute(typeof(SyncTestConfiguration), true), Logger);

        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.False);
            Assert.That(row.PropertyDefinitionsJson, Is.EqualTo("kept"));
        });
    }

    [Test]
    public void Sync_SupportsListChanged_UpdatesIt()
    {
        var row = new WidgetRegistrationDTO { SupportsList = false };

        Assert.Multiple(() =>
        {
            Assert.That(CmsWidgetRegistrationSeeder.Sync(row, "SyncTest", Attribute(null, true), Logger), Is.True);
            Assert.That(row.SupportsList, Is.True);
        });
    }

    [Test]
    public void Sync_ConfigurationTypeMoved_RewritesNameAndPropertyDefinitions()
    {
        var row = new WidgetRegistrationDTO
        {
            ConfigurationTypeName = "WebWayCMS.Models.Old.SyncTestConfiguration",
            PropertyDefinitionsJson = "[]",
        };

        var changed = CmsWidgetRegistrationSeeder.Sync(row, "SyncTest", Attribute(typeof(SyncTestConfiguration)), Logger);

        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.True);
            Assert.That(row.ConfigurationTypeName, Is.EqualTo(typeof(SyncTestConfiguration).FullName));
            Assert.That(row.PropertyDefinitionsJson, Does.Contain(nameof(SyncTestConfiguration.Heading)));
        });
    }

    [Test]
    public void Sync_ConfigurationTypeRemoved_ClearsNameAndPropertyDefinitions()
    {
        var row = new WidgetRegistrationDTO
        {
            ConfigurationTypeName = typeof(SyncTestConfiguration).FullName,
            PropertyDefinitionsJson = "[{\"name\":\"Heading\"}]",
        };

        var changed = CmsWidgetRegistrationSeeder.Sync(row, "SyncTest", Attribute(null), Logger);

        Assert.Multiple(() =>
        {
            Assert.That(changed, Is.True);
            Assert.That(row.ConfigurationTypeName, Is.Null);
            Assert.That(row.PropertyDefinitionsJson, Is.EqualTo(Forms.PropertyDefinitionsJson.Empty));
        });
    }
}
