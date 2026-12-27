using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Core.Tests;

/// <summary>Which permissions an item's grid shows, and on what each is asked.</summary>
[TestFixture]
public class ItemPermissionColumnsTests
{
    private static readonly string[] Base =
    [
        ContentPermissions.All, ContentPermissions.View, ContentPermissions.Edit, ContentPermissions.Move, ContentPermissions.Publish,
        ContentPermissions.Restore,
    ];

    [TestCase("contentzoneitems", false)]
    [TestCase("pages", true)]
    public void For_AWidgetWithoutZones_OrAnotherType_AsksTheItemItself(string contentType, bool hasChildren)
    {
        var columns = ItemPermissionColumns.For(contentType, hasChildren);

        Assert.Multiple(() =>
        {
            Assert.That(columns.Select(c => c.Permission), Is.EqualTo(Base));
            Assert.That(columns.Select(c => c.ChildContentType), Is.All.Null);
            Assert.That(columns.Where(c => c.State != null).Select(c => (c.Permission, c.State)),
                Is.EqualTo(new[] { (ContentPermissions.View, (ContentVersionState?)ContentVersionState.Published) }));
            Assert.That(columns.Select(c => c.DisplayName),
                Is.EqualTo(new[] { "All permissions", "View", "Edit", "Move and reorder", "Publish", "Restore a version" }));
        });
    }

    [Test]
    public void For_AContainerWidget_AddsWidgets_AskedForAChild()
    {
        var columns = ItemPermissionColumns.For("contentzoneitems", hasChildren: true);

        Assert.Multiple(() =>
        {
            Assert.That(columns.Select(c => c.Permission), Is.EquivalentTo(Base.Append(ContentPermissions.Create)));
            Assert.That(columns.Where(c => c.ChildContentType != null).Select(c => (c.Permission, c.DisplayName, c.ChildContentType)),
                Is.EqualTo(new[] { (ContentPermissions.Create, ItemPermissionColumns.AddWidgetsName, "contentzoneitems") }));
        });
    }

    [Test]
    public void For_AZone_AsksEverythingButAll_ForTheWidgetsInIt()
    {
        var columns = ItemPermissionColumns.For("ContentZones", hasChildren: false);

        Assert.Multiple(() =>
        {
            Assert.That(columns.Select(c => c.Permission), Is.EquivalentTo(Base.Append(ContentPermissions.Create)));
            Assert.That(columns.Where(c => c.ChildContentType == null).Select(c => c.Permission), Is.EqualTo(new[] { ContentPermissions.All }));
        });
    }

    [Test]
    public void For_ABlankType_Throws() => Assert.That(() => ItemPermissionColumns.For(" ", false), Throws.ArgumentException);
}
