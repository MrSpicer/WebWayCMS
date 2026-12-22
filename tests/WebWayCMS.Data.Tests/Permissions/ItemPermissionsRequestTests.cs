using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>The request built for an item, and the labels that name items on a screen.</summary>
[TestFixture]
public class ItemPermissionsRequestTests
{
    private string _db = null!;
    private readonly Guid _creator = Guid.NewGuid();

    [SetUp]
    public void SetUp() => _db = TestContexts.NewDb();

    private ItemPermissions Items()
    {
        var context = TestContexts.Cms(_db);
        return new ItemPermissions(context, new ContentAncestry(context), Substitute.For<IPermissionService>());
    }

    private Guid Node(string type = "pages", params (string Culture, string Title)[] drafts)
    {
        var nodeId = Guid.NewGuid();
        using var db = TestContexts.Cms(_db);
        db.Add(new ContentNode { Id = nodeId, ContentTypeKey = type, CreatedBy = _creator });
        foreach (var (culture, title) in drafts)
            db.Add(new ContentVersion
            {
                Id = Guid.NewGuid(), NodeId = nodeId, Culture = culture, Title = title,
                State = ContentVersionState.Approved, IsCurrentDraft = true,
            });
        db.SaveChanges();
        return nodeId;
    }

    [Test]
    public async Task RequestForAsync_DescribesTheItem()
    {
        var page = Node(drafts: ("", "Home"));

        var request = await Items().RequestForAsync(ContentPermissions.Edit, page);

        Assert.Multiple(() =>
        {
            Assert.That(request!.Permission, Is.EqualTo(ContentPermissions.Edit));
            Assert.That(request.ContentType, Is.EqualTo("pages"));
            Assert.That(request.NodeId, Is.EqualTo(page));
            Assert.That(request.CreatedBy, Is.EqualTo(_creator.ToString()));
            Assert.That(request.State, Is.EqualTo(ContentVersionState.Approved));
        });
    }

    [Test]
    public async Task RequestForAsync_AGivenState_WinsOverTheDrafts()
    {
        var page = Node(drafts: ("", "Home"));

        var request = await Items().RequestForAsync(ContentPermissions.View, page, ContentVersionState.Published);

        Assert.That(request!.State, Is.EqualTo(ContentVersionState.Published));
    }

    [Test]
    public async Task RequestForAsync_UnknownItem_IsNull()
    {
        Assert.That(await Items().RequestForAsync(ContentPermissions.View, Guid.NewGuid()), Is.Null);
        Assert.That(() => Items().RequestForAsync(" ", Guid.NewGuid()), Throws.ArgumentException);
    }

    [Test]
    public async Task LabelsAsync_NamesEachKnownItem_ByTheDefaultVariantsTitle()
    {
        var both = Node("faqs", ("fr", "Bonjour"), ("", "Hello"));
        var frenchOnly = Node("pages", ("fr", "Accueil"));
        var noDraft = Node("pages");

        var labels = await Items().LabelsAsync([both, frenchOnly, noDraft, Guid.NewGuid()]);

        Assert.That(labels, Is.EqualTo(new Dictionary<Guid, ContentItemLabel>
        {
            [both] = new("faqs", "Hello"),
            [frenchOnly] = new("pages", "Accueil"),
            [noDraft] = new("pages", string.Empty),
        }));
    }

    [Test]
    public async Task LabelsAsync_NoIds_IsEmpty_AndNullThrows()
    {
        Assert.That(await Items().LabelsAsync([]), Is.Empty);
        Assert.That(() => Items().LabelsAsync(null!), Throws.ArgumentNullException);
    }
}
