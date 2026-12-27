using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentOperations;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Core.Tests.ContentOperations;

[TestFixture]
public class ContentOperationRulesTests
{
    private readonly OperationSetup _setup = new();

    [Test]
    public void ToVariant_ResolvesTheSitesCultures_AndRefusesUnknownOnes()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en", true, 0), new SiteCultureInfo("fr", false, 1)]);

        Assert.Multiple(() =>
        {
            Assert.That(ContentOperationRules.ToVariant(null, null, site, null, null), Is.EqualTo((ContentVariant.Default, (ContentOperationError?)null)));
            Assert.That(ContentOperationRules.ToVariant("EN", null, site, null, null).Variant, Is.EqualTo(ContentVariant.Default));
            Assert.That(ContentOperationRules.ToVariant("fr", null, site, null, null).Variant.Culture, Is.EqualTo("fr"));
            Assert.That(ContentOperationRules.ToVariant("de", null, site, null, null).Error!.Kind, Is.EqualTo(ContentFailureKind.Invalid));
            Assert.That(ContentOperationRules.ToVariant("not a tag", null, site, null, null).Error!.Message, Does.Contain("not a valid culture"));
        });
    }

    [Test]
    public void ToVariant_AcceptsOnlyRegisteredSegments()
    {
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns(ContentSegments.AxisName);
        axis.GetOptions().Returns([new ContentVariantAxisOption { Value = "vip", Label = "VIP" }]);

        Assert.Multiple(() =>
        {
            Assert.That(ContentOperationRules.ToVariant(null, "vip", null, [axis], null).Variant.Segment, Is.EqualTo("vip"));
            Assert.That(ContentOperationRules.ToVariant(null, "other", null, [axis], null).Error!.Message, Does.Contain("not a known segment"));
            Assert.That(ContentOperationRules.ToVariant(null, new string('s', ContentSegments.MaxLength + 1), null, [axis], null).Error!.Message,
                Does.Contain("too long"));
        });
    }

    [Test]
    public async Task RefuseAsync_WithoutAGate_Refuses()
    {
        var refused = await ContentOperationRules.RefuseAsync(_setup.Articles, new ContentOperation(ContentLifecycleAction.Save, "articles"), null);

        Assert.That(refused, Is.EqualTo(new ContentOperationError(ContentFailureKind.Forbidden, "You do not have permission to change 'articles' content.")));
    }

    [TestCase(ContentLifecycleAction.Publish, "publish")]
    [TestCase(ContentLifecycleAction.Unpublish, "publish")]
    [TestCase(ContentLifecycleAction.Submit, "submit")]
    [TestCase(ContentLifecycleAction.Approve, "approve")]
    [TestCase(ContentLifecycleAction.Reject, "reject")]
    [TestCase(ContentLifecycleAction.Delete, "change")]
    public async Task RefuseAsync_Denied_NamesWhatTheCallerMayNotDo(ContentLifecycleAction action, string verb)
    {
        _setup.Decision = ContentGuardDecision.Deny("no");

        var refused = await ContentOperationRules.RefuseAsync(_setup.Articles, new ContentOperation(action, "articles"), _setup.Lifecycle);

        Assert.That(refused!.Message, Is.EqualTo($"You do not have permission to {verb} 'articles' content."));
    }

    [Test]
    public async Task RefuseAsync_AboutTheItemsState_GivesTheReason()
    {
        _setup.Decision = ContentGuardDecision.Deny(RecycleBinLifecycleGuard.InBinMessage);

        var refused = await ContentOperationRules.RefuseAsync(_setup.Articles, new ContentOperation(ContentLifecycleAction.Save, "articles"), _setup.Lifecycle);

        Assert.That(refused, Is.EqualTo(new ContentOperationError(ContentFailureKind.Refused, RecycleBinLifecycleGuard.InBinMessage)));
    }

    [Test]
    public async Task WithoutTheServices_ReadsAreAllowed_AndNamedPermissionsAreNot()
    {
        var id = Guid.NewGuid();

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(await ContentOperationRules.RefuseTypeViewAsync(null, null, "x"), Is.Null);
            Assert.That(await ContentOperationRules.RefuseTypeFormAsync(null, null, "x"), Is.Null);
            Assert.That(await ContentOperationRules.RefuseViewAsync(null, null, "x", id), Is.Null);
            Assert.That(await ContentOperationRules.VersionNodeAsync(null, null, id), Is.EqualTo(((Guid?)null, (ContentOperationError?)null)));
            Assert.That(await ContentOperationRules.HideFieldsAsync(null, "x", id, new OperationForm()), Is.Empty);
            Assert.That((await ContentOperationRules.RefusePermissionAsync(null, null, "a.b"))!.Kind, Is.EqualTo(ContentFailureKind.Forbidden));
        });
    }

    [Test]
    public async Task RefuseTypeFormAsync_NeedsViewOrCreate()
    {
        _setup.Granted = r => r.Permission == ContentPermissions.Create;
        var creator = await ContentOperationRules.RefuseTypeFormAsync(null, _setup.Permissions, "articles");
        _setup.Granted = _ => false;
        var nobody = await ContentOperationRules.RefuseTypeFormAsync(null, _setup.Permissions, "articles");

        Assert.Multiple(() =>
        {
            Assert.That(creator, Is.Null);
            Assert.That(nobody!.Kind, Is.EqualTo(ContentFailureKind.Forbidden));
        });
    }

    [Test]
    public async Task HideFieldsAsync_EmptiesEachHiddenFieldThatCanBeSet()
    {
        _setup.Hidden = [nameof(OperationForm.Title), nameof(OperationForm.Rank), nameof(OperationForm.Computed)];
        var form = new OperationForm { Title = "t", Rank = 3, Body = "b" };

        var hidden = await ContentOperationRules.HideFieldsAsync(_setup.Fields, "articles", _setup.Node, form);

        Assert.Multiple(() =>
        {
            Assert.That((form.Title, form.Rank, form.Body), Is.EqualTo(((string?)null, 0, "b")));
            Assert.That(hidden, Is.EqualTo(_setup.Hidden));
        });
        await _setup.Fields.Received(1).HideSettingsAsync("articles", _setup.Node, form, Arg.Any<CancellationToken>());
    }

    [Test]
    public void DescribeFields_ListsVisibleFieldsAndRelations_InOrder()
    {
        var fields = ContentOperationRules.DescribeFields(new OperationForm());

        Assert.Multiple(() =>
        {
            Assert.That(fields.Select(f => f.Name), Is.EqualTo(new[] { "listId", "title", "body", "rank", "imageId" }));
            Assert.That(fields[0].Relation, Is.EqualTo(new ContentRelationInfo("containment", "lists", false, true)));
            Assert.That((fields[0].EditorType, fields[0].Label, fields[0].Required), Is.EqualTo(("Guid", "ListId", true)));
            Assert.That((fields[1].Required, fields[1].HelpText), Is.EqualTo((true, (string?)null)));
            Assert.That((fields[2].Required, fields[2].HelpText), Is.EqualTo((true, "The body")));
            Assert.That((fields[4].EditorType, fields[4].Required), Is.EqualTo(("Dropdown", false)));
        });
    }
}
