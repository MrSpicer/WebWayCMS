using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>A content permission on one existing item, with its type, creator, state and parents looked up.</summary>
[TestFixture]
public class ItemPermissionsTests
{
    private string _db = null!;
    private readonly Guid _creator = Guid.NewGuid();
    private IPermissionService _permissions = null!;
    private PermissionRequest? _asked;

    private static readonly ClaimsPrincipal Editor =
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Role, "Editor")], "Test"));

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _asked = null;
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Do<PermissionRequest>(r => _asked = r), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
    }

    private Guid Page(Guid? parent = null)
    {
        var nodeId = Guid.NewGuid();
        using var db = TestContexts.Cms(_db);
        db.Add(new ContentNode { Id = nodeId, ContentTypeKey = "pages", CreatedBy = _creator });
        var version = new ContentVersion { Id = Guid.NewGuid(), NodeId = nodeId, State = ContentVersionState.InReview, IsCurrentDraft = true };
        db.Add(version);
        if (parent is { } p)
            db.Add(new ContentRelation { Id = Guid.NewGuid(), SourceVersionId = version.Id, TargetNodeId = p, Kind = RelationKind.Containment, Name = "Parent" });
        db.SaveChanges();
        return nodeId;
    }

    private ItemPermissions Items()
    {
        var context = TestContexts.Cms(_db);
        return new ItemPermissions(context, new ContentAncestry(context), _permissions);
    }

    [Test]
    public async Task AllowsAsync_AsksAboutTheItemWithItsFacts()
    {
        var parent = Page();
        var page = Page(parent);

        var allowed = await Items().AllowsAsync(Editor, ContentPermissions.Restore, page);

        Assert.Multiple(() =>
        {
            Assert.That(allowed, Is.True);
            Assert.That(_asked!.Permission, Is.EqualTo(ContentPermissions.Restore));
            Assert.That(_asked.ContentType, Is.EqualTo("pages"));
            Assert.That(_asked.NodeId, Is.EqualTo(page));
            Assert.That(_asked.Ancestors, Is.EqualTo(new[] { parent }));
            Assert.That(_asked.CreatedBy, Is.EqualTo(_creator.ToString()));
            Assert.That(_asked.State, Is.EqualTo(ContentVersionState.InReview));
        });
        await _permissions.Received(1).CheckAsync(Arg.Is<PermissionSubject>(s => s.UserId == "u1" && s.Roles.Contains("Editor")),
            Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task AllowsAsync_AGivenState_WinsOverTheDrafts()
    {
        var page = Page();

        await Items().AllowsAsync(Editor, ContentPermissions.View, page, ContentVersionState.Draft);

        Assert.That(_asked!.State, Is.EqualTo(ContentVersionState.Draft));
    }

    [Test]
    public async Task AllowsAsync_TheRulesRefusal_IsFalse()
    {
        var page = Page();
        _permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.NoRule));

        Assert.That(await Items().AllowsAsync(Editor, ContentPermissions.View, page), Is.False);
    }

    [Test]
    public async Task AllowsAsync_UnknownItem_IsFalse_WithoutAsking()
    {
        Assert.That(await Items().AllowsAsync(Editor, ContentPermissions.View, Guid.NewGuid()), Is.False);
        Assert.That(_asked, Is.Null);
    }

    private Guid Archived(Guid nodeId)
    {
        using var db = TestContexts.Cms(_db);
        var version = new ContentVersion { Id = Guid.NewGuid(), NodeId = nodeId, State = ContentVersionState.Archived };
        db.Add(version);
        db.SaveChanges();
        return version.Id;
    }

    [Test]
    public async Task AllowsVersionAsync_AsksAboutTheVersionsItemInItsState()
    {
        var page = Page();
        var version = Archived(page);

        var allowed = await Items().AllowsVersionAsync(Editor, ContentPermissions.View, version);

        Assert.Multiple(() =>
        {
            Assert.That(allowed, Is.True);
            Assert.That(_asked!.NodeId, Is.EqualTo(page));
            Assert.That(_asked.State, Is.EqualTo(ContentVersionState.Archived));
            Assert.That(_asked.Permission, Is.EqualTo(ContentPermissions.View));
        });
    }

    [Test]
    public async Task AllowsVersionAsync_AnUnknownVersion_IsNotAllowed()
    {
        Assert.That(await Items().AllowsVersionAsync(Editor, ContentPermissions.View, Guid.NewGuid()), Is.False);
        Assert.That(_asked, Is.Null);
        Assert.That(() => Items().AllowsVersionAsync(Editor, " ", Guid.NewGuid()), Throws.ArgumentException);
    }

    [Test]
    public async Task NodeOfVersionAsync_TheVersionsItem_OrNull()
    {
        var page = Page();
        var version = Archived(page);

        Assert.Multiple(async () =>
        {
            Assert.That(await Items().NodeOfVersionAsync(version), Is.EqualTo(page));
            Assert.That(await Items().NodeOfVersionAsync(Guid.NewGuid()), Is.Null);
        });
    }

    [Test]
    public async Task VariantOfVersionAsync_TheVersionsLanguageAndSegment_OrNull()
    {
        var page = Page();
        var version = Guid.NewGuid();
        await using (var db = TestContexts.Cms(_db))
        {
            db.Add(new ContentVersion { Id = version, NodeId = page, State = ContentVersionState.Archived, Culture = "fr", Segment = "vip" });
            await db.SaveChangesAsync();
        }

        Assert.That(
            (await Items().VariantOfVersionAsync(version), await Items().VariantOfVersionAsync(Guid.NewGuid())),
            Is.EqualTo(((ContentVariant?)new ContentVariant("fr", "vip"), (ContentVariant?)null)));
    }

    [Test]
    public void AllowsAsync_NoPermission_Throws()
        => Assert.That(() => Items().AllowsAsync(Editor, " ", Guid.NewGuid()), Throws.InstanceOf<ArgumentException>());

    [Test]
    public void Constructor_Null_Throws()
    {
        var context = TestContexts.Cms(_db);
        var ancestry = new ContentAncestry(context);
        Assert.Multiple(() =>
        {
            Assert.That(() => new ItemPermissions(null!, ancestry, _permissions), Throws.ArgumentNullException);
            Assert.That(() => new ItemPermissions(context, null!, _permissions), Throws.ArgumentNullException);
            Assert.That(() => new ItemPermissions(context, ancestry, null!), Throws.ArgumentNullException);
        });
    }
}
