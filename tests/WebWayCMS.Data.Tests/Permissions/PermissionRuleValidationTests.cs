using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>Which rules <see cref="PermissionRuleService.Validate"/> accepts.</summary>
[TestFixture]
public class PermissionRuleValidationTests
{
    private static PermissionRuleDTO Rule => new() { RoleName = "Editor", Permission = ContentPermissions.Edit };

    private static IEnumerable<TestCaseData> Invalid()
    {
        yield return new TestCaseData(Rule with { RoleName = " " }, "A rule needs a role name of at most 256 characters.").SetName("BlankRole");
        yield return new TestCaseData(Rule with { RoleName = new string('r', 257) }, "A rule needs a role name of at most 256 characters.").SetName("LongRole");
        yield return new TestCaseData(Rule with { Permission = "" }, "A rule needs a permission key of at most 128 characters, without spaces.").SetName("BlankPermission");
        yield return new TestCaseData(Rule with { Permission = new string('p', 129) }, "A rule needs a permission key of at most 128 characters, without spaces.").SetName("LongPermission");
        yield return new TestCaseData(Rule with { Permission = "a b" }, "A rule needs a permission key of at most 128 characters, without spaces.").SetName("SpacedPermission");
        yield return new TestCaseData(Rule with { Effect = (PermissionEffect)9 }, "A rule has a value outside its allowed range.").SetName("BadEffect");
        yield return new TestCaseData(Rule with { Scope = (PermissionRuleScope)9 }, "A rule has a value outside its allowed range.").SetName("BadScope");
        yield return new TestCaseData(Rule with { TargetKind = (PermissionTargetKind)9 }, "A rule has a value outside its allowed range.").SetName("BadTarget");
        yield return new TestCaseData(Rule with { Coverage = (PermissionItemCoverage)9 }, "A rule has a value outside its allowed range.").SetName("BadCoverage");
        yield return new TestCaseData(Rule with { VersionState = (ContentVersionState)99 }, "A rule has a value outside its allowed range.").SetName("BadState");
        yield return new TestCaseData(Rule with { ScopeId = Guid.NewGuid() }, "A system rule has no scope id; a tenant or site rule needs one.").SetName("SystemWithScopeId");
        yield return new TestCaseData(Rule with { Scope = PermissionRuleScope.Site }, "A system rule has no scope id; a tenant or site rule needs one.").SetName("SiteWithoutScopeId");
        yield return new TestCaseData(Rule with { Scope = PermissionRuleScope.Tenant, ScopeId = Guid.Empty }, "A system rule has no scope id; a tenant or site rule needs one.").SetName("EmptyScopeId");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.Item }, "An item rule needs the item's id, and only an item rule has one.").SetName("ItemWithoutNode");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.Item, NodeId = Guid.Empty }, "An item rule needs the item's id, and only an item rule has one.").SetName("ItemWithEmptyNode");
        yield return new TestCaseData(Rule with { NodeId = Guid.NewGuid() }, "An item rule needs the item's id, and only an item rule has one.").SetName("NodeOnNonItem");
        yield return new TestCaseData(Rule with { NodeId = Guid.Empty }, "An item rule needs the item's id, and only an item rule has one.").SetName("EmptyNodeOnNonItem");
        yield return new TestCaseData(Rule with { Coverage = PermissionItemCoverage.Item }, "Only an item rule says which items it covers.").SetName("CoverageOnNonItem");
        yield return new TestCaseData(Rule with { TargetKey = "pages" }, "A rule on everything or on an item has no target key.").SetName("KeyOnEverything");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.ContentType }, "A rule on a content type, field, widget or page type needs its key, of at most 200 characters.").SetName("TypeWithoutKey");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.Widget, TargetKey = new string('w', 201) }, "A rule on a content type, field, widget or page type needs its key, of at most 200 characters.").SetName("LongKey");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.Field, TargetKey = "pages" }, "A field rule's key is \"{contentType}/{field}\".").SetName("FieldWithoutSlash");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.Field, TargetKey = "pages/ title" }, "A field rule's key is \"{contentType}/{field}\".").SetName("FieldWithSpace");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.Field, TargetKey = "pages/" }, "A field rule's key is \"{contentType}/{field}\".").SetName("FieldEmpty");
        yield return new TestCaseData(Rule with { Culture = new string('c', 33) }, "A rule's culture is at most 32 characters, and its segment at most 64.").SetName("LongCulture");
        yield return new TestCaseData(Rule with { Segment = new string('s', 65) }, "A rule's culture is at most 32 characters, and its segment at most 64.").SetName("LongSegment");
    }

    [TestCaseSource(nameof(Invalid))]
    public void Validate_InvalidRule_SaysWhy(PermissionRuleDTO rule, string expected)
        => Assert.That(PermissionRuleService.Validate(rule), Is.EqualTo(expected));

    private static IEnumerable<TestCaseData> Valid()
    {
        yield return new TestCaseData(Rule).SetName("Everything");
        yield return new TestCaseData(Rule with { Permission = ContentPermissions.All, Scope = PermissionRuleScope.Site, ScopeId = Guid.NewGuid() }).SetName("SiteWildcard");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.Field, TargetKey = "pages/title", Culture = "fr", Segment = "s", VersionState = ContentVersionState.Draft, OwnContentOnly = true }).SetName("FieldWithConditions");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.Item, NodeId = Guid.NewGuid(), Coverage = PermissionItemCoverage.Descendants }).SetName("Item");
        yield return new TestCaseData(Rule with { TargetKind = PermissionTargetKind.PageType, TargetKey = "GenericPage" }).SetName("PageType");
    }

    [TestCaseSource(nameof(Valid))]
    public void Validate_ValidRule_IsNull(PermissionRuleDTO rule) => Assert.That(PermissionRuleService.Validate(rule), Is.Null);

    [Test]
    public void Validate_Null_Throws() => Assert.That(() => PermissionRuleService.Validate(null!), Throws.ArgumentNullException);
}
