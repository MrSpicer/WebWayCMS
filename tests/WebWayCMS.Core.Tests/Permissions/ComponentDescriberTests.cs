using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Page;
using WebWayCMS.Pages;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>The components of zone items (widgets) and pages (page types): the stored one, a row's or form's, and their settings.</summary>
[TestFixture]
public class ComponentDescriberTests
{
    private CmsDbContext _db = null!;
    private IWidgetRegistry _widgets = null!;
    private IPageControllerRegistry _pageTypes = null!;

    [SetUp]
    public void SetUp()
    {
        _db = new CmsDbContext(new DbContextOptionsBuilder<CmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .Options);
        _widgets = Substitute.For<IWidgetRegistry>();
        _widgets.GetByNameAsync("Hero", Arg.Any<CancellationToken>())
            .Returns(new WidgetRegistrationInfo { Name = "Hero", ConfigurationTypeName = typeof(FixtureWidgetSettings).AssemblyQualifiedName });
        _pageTypes = Substitute.For<IPageControllerRegistry>();
        _pageTypes.GetByNameAsync("Landing", Arg.Any<CancellationToken>())
            .Returns(new PageControllerInfo { Name = "Landing", ConfigurationType = typeof(FixtureWidgetSettings) });
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    private static ContentVersion Version(Guid node, string type, bool current) => new()
    {
        Id = Guid.NewGuid(),
        NodeId = node,
        Node = new ContentNode { Id = node, ContentTypeKey = type },
        IsCurrentDraft = current,
        Title = type,
    };

    [Test]
    public async Task ZoneItems_NameTheWidgetOfTheCurrentDraft()
    {
        var node = Guid.NewGuid();
        var current = Version(node, "contentzoneitems", true);
        _db.AddRange(new ContentZoneItemDTO { VersionId = current.Id, Version = current, ComponentName = "Hero" });
        await _db.SaveChangesAsync();
        var describer = new ZoneItemComponentDescriber(_db, _widgets);

        Assert.Multiple(async () =>
        {
            Assert.That(describer.ContentType, Is.EqualTo("contentzoneitems"));
            Assert.That(describer.Kind, Is.EqualTo(PermissionTargetKind.Widget));
            Assert.That(await describer.CurrentKeyAsync(node), Is.EqualTo("Hero"));
            Assert.That(await describer.CurrentKeyAsync(Guid.NewGuid()), Is.Null);
            Assert.That(await describer.SettingsTypeAsync("Hero"), Is.EqualTo(typeof(FixtureWidgetSettings)));
        });
    }

    [Test]
    public async Task ZoneItems_DescribeRowsAndForms_AndSetAFormsSettings()
    {
        var describer = new ZoneItemComponentDescriber(_db, _widgets);
        var row = new ContentZoneItemDTO { ComponentName = "Hero", ComponentPropertiesJson = "{\"heading\":\"h\"}" };
        var form = new ContentZoneItemUpsertViewModel { ComponentName = "Hero", ComponentPropertiesJson = " " };

        var fromRow = await describer.DescribeAsync(row);
        var fromForm = await describer.DescribeAsync(form);
        var set = describer.TrySetSettings(form, "{\"a\":1}");

        Assert.Multiple(async () =>
        {
            Assert.That(fromRow!.Key, Is.EqualTo("Hero"));
            Assert.That(fromRow.SettingsJson, Does.Contain("\"h\""));
            Assert.That(fromForm, Is.EqualTo(new Services.Permissions.ContentComponent("Hero", "{}")));
            Assert.That(await describer.DescribeAsync(new ContentZoneItemUpsertViewModel { ComponentName = "Hero", ComponentPropertiesJson = "{\"x\":1}" }),
                Is.EqualTo(new Services.Permissions.ContentComponent("Hero", "{\"x\":1}")));
            Assert.That(await describer.DescribeAsync(new object()), Is.Null);
            Assert.That(set, Is.True);
            Assert.That(form.ComponentPropertiesJson, Is.EqualTo("{\"a\":1}"));
            Assert.That(describer.TrySetSettings(new object(), "{}"), Is.False);
            Assert.That(async () => await describer.DescribeAsync(null!), Throws.ArgumentNullException);
            Assert.Throws<ArgumentNullException>(() => describer.TrySetSettings(form, null!));
            Assert.Throws<ArgumentNullException>(() => new ZoneItemComponentDescriber(null!, _widgets));
            Assert.Throws<ArgumentNullException>(() => new ZoneItemComponentDescriber(_db, null!));
        });
    }

    [Test]
    public async Task Pages_NameThePageTypeOfTheCurrentDraft()
    {
        var node = Guid.NewGuid();
        var old = Version(node, "pages", false);
        var current = Version(node, "pages", true);
        current.Node = old.Node;
        _db.AddRange(new PageDTO { VersionId = old.Id, Version = old, ControllerName = "Old" },
            new PageDTO { VersionId = current.Id, Version = current, ControllerName = "Landing" });
        await _db.SaveChangesAsync();
        var describer = new PageComponentDescriber(_db, _pageTypes);

        Assert.Multiple(async () =>
        {
            Assert.That(describer.ContentType, Is.EqualTo("pages"));
            Assert.That(describer.Kind, Is.EqualTo(PermissionTargetKind.PageType));
            Assert.That(await describer.CurrentKeyAsync(node), Is.EqualTo("Landing"));
            Assert.That(await describer.SettingsTypeAsync("Landing"), Is.EqualTo(typeof(FixtureWidgetSettings)));
            Assert.That(await describer.SettingsTypeAsync("Missing"), Is.Null);
        });
    }

    [Test]
    public async Task Pages_DescribeRowsAndForms_AndSetAFormsSettings()
    {
        var describer = new PageComponentDescriber(_db, _pageTypes);
        var row = new PageDTO { ControllerName = "Landing", ConfigurationJson = "{\"heading\":\"h\"}" };
        var form = new PageUpsertViewModel { ControllerName = "Landing", ConfigurationJson = "" };

        var fromRow = await describer.DescribeAsync(row);
        var fromForm = await describer.DescribeAsync(form);
        var set = describer.TrySetSettings(form, "{\"a\":1}");

        Assert.Multiple(async () =>
        {
            Assert.That(fromRow!.Key, Is.EqualTo("Landing"));
            Assert.That(fromRow.SettingsJson, Does.Contain("\"h\""));
            Assert.That(fromForm, Is.EqualTo(new Services.Permissions.ContentComponent("Landing", "{}")));
            Assert.That(await describer.DescribeAsync(new PageUpsertViewModel { ControllerName = "Landing", ConfigurationJson = "{\"x\":1}" }),
                Is.EqualTo(new Services.Permissions.ContentComponent("Landing", "{\"x\":1}")));
            Assert.That(await describer.DescribeAsync(new object()), Is.Null);
            Assert.That(set, Is.True);
            Assert.That(form.ConfigurationJson, Is.EqualTo("{\"a\":1}"));
            Assert.That(describer.TrySetSettings(new object(), "{}"), Is.False);
            Assert.That(async () => await describer.DescribeAsync(null!), Throws.ArgumentNullException);
            Assert.Throws<ArgumentNullException>(() => describer.TrySetSettings(form, null!));
            Assert.Throws<ArgumentNullException>(() => new PageComponentDescriber(null!, _pageTypes));
            Assert.Throws<ArgumentNullException>(() => new PageComponentDescriber(_db, null!));
        });
    }
}
