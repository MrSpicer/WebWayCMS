using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>The precedence of rules, one case per step, and the conditions that make a rule apply.</summary>
[TestFixture]
public class PermissionRuleSetTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid OtherTenant = Guid.NewGuid();
    private static readonly Guid Site = Guid.NewGuid();
    private static readonly Guid OtherSite = Guid.NewGuid();
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Guid Parent = Guid.NewGuid();
    private static readonly Guid GrandParent = Guid.NewGuid();
    private static readonly DateTime Start = new(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc);
    private static int _order;

    private static readonly PermissionSubject Editor = new("u1", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Editor" }, true, false);
    private static readonly PermissionSubject Member = new("u2", new HashSet<string>(), true, false);

    private static PermissionRuleDTO Rule(string role, string permission, PermissionEffect effect,
        PermissionRuleScope scope = PermissionRuleScope.System, Guid? scopeId = null,
        PermissionTargetKind kind = PermissionTargetKind.Everything, string? key = null,
        Guid? node = null, PermissionItemCoverage coverage = PermissionItemCoverage.ItemAndDescendants,
        bool own = false, string? culture = null, string? segment = null, ContentVersionState? state = null)
        => new()
        {
            Id = Guid.NewGuid(),
            RoleName = role,
            Permission = permission,
            Effect = effect,
            Scope = scope,
            ScopeId = scopeId,
            TargetKind = node == null ? kind : PermissionTargetKind.Item,
            TargetKey = key,
            NodeId = node,
            Coverage = coverage,
            OwnContentOnly = own,
            Culture = culture,
            Segment = segment,
            VersionState = state,
            CreatedUtc = Start.AddMinutes(Interlocked.Increment(ref _order)),
        };

    private const string Edit = ContentPermissions.Edit;
    private const PermissionEffect Allow = PermissionEffect.Allow;
    private const PermissionEffect Deny = PermissionEffect.Deny;

    private static readonly PermissionRequest EditFaq = new(Edit) { ContentType = "faqs", NodeId = Item, Ancestors = [Parent, GrandParent] };

    private static IEnumerable<TestCaseData> Cases()
    {
        TestCaseData Case(string name, bool allowed, PermissionRuleDTO[] rules, PermissionRequest? request = null, PermissionSubject? subject = null,
            Guid? tenant = null, Guid? site = null, bool noScope = false)
            => new TestCaseData(rules, request ?? EditFaq, subject ?? Editor, noScope ? null : tenant ?? Tenant, noScope ? null : site ?? Site, allowed)
                .SetName(name);

        // Targets, most specific first.
        yield return Case("Field beats type", false, [Rule("Editor", Edit, Allow, kind: PermissionTargetKind.ContentType, key: "faqs"),
            Rule("Editor", Edit, Deny, kind: PermissionTargetKind.Field, key: "FAQS/Title")], EditFaq with { Field = "title" });
        yield return Case("Field beats item", true, [Rule("Editor", Edit, Deny, node: Item),
            Rule("Editor", Edit, Allow, kind: PermissionTargetKind.Field, key: "faqs/title")], EditFaq with { Field = "title" });
        yield return Case("A field rule of another field is ignored", true, [Rule("Editor", Edit, Allow),
            Rule("Editor", Edit, Deny, kind: PermissionTargetKind.Field, key: "faqs/body")], EditFaq with { Field = "title" });
        yield return Case("A field without its type has no field rules", true, [Rule("Editor", Edit, Allow),
            Rule("Editor", Edit, Deny, kind: PermissionTargetKind.Field, key: "faqs/title")], new PermissionRequest(Edit) { Field = "title" });
        var setting = EditFaq with { Field = "secret", ComponentKind = PermissionTargetKind.Widget, ComponentKey = "Hero" };
        yield return Case("A setting's rule is keyed by its component", false, [Rule("Editor", Edit, Allow),
            Rule("Editor", Edit, Deny, kind: PermissionTargetKind.Field, key: "hero/secret")], setting);
        yield return Case("A setting is not its type's field", true, [Rule("Editor", Edit, Allow),
            Rule("Editor", Edit, Deny, kind: PermissionTargetKind.Field, key: "faqs/secret")], setting);
        yield return Case("A setting without its component has no field rules", true, [Rule("Editor", Edit, Allow),
            Rule("Editor", Edit, Deny, kind: PermissionTargetKind.Field, key: "faqs/secret")], setting with { ComponentKey = null });
        yield return Case("Item beats parent", true, [Rule("Editor", Edit, Deny, node: Parent), Rule("Editor", Edit, Allow, node: Item)]);
        yield return Case("Nearest parent wins", true, [Rule("Editor", Edit, Deny, node: GrandParent), Rule("Editor", Edit, Allow, node: Parent)]);
        yield return Case("Parent beats type", false, [Rule("Editor", Edit, Allow, kind: PermissionTargetKind.ContentType, key: "faqs"), Rule("Editor", Edit, Deny, node: GrandParent)]);
        yield return Case("An item-only rule doesn't cover descendants", true, [Rule("Editor", Edit, Allow),
            Rule("Editor", Edit, Deny, node: Parent, coverage: PermissionItemCoverage.Item)]);
        yield return Case("A descendants-only rule doesn't cover the item", true, [Rule("Editor", Edit, Allow),
            Rule("Editor", Edit, Deny, node: Item, coverage: PermissionItemCoverage.Descendants)]);
        yield return Case("Type beats everything", true, [Rule("Editor", Edit, Deny), Rule("Editor", Edit, Allow, kind: PermissionTargetKind.ContentType, key: "faqs")]);
        yield return Case("Another type's rule is ignored", false, [Rule("Editor", Edit, Deny), Rule("Editor", Edit, Allow, kind: PermissionTargetKind.ContentType, key: "pages")]);
        yield return Case("A type rule needs a type", false, [Rule("Editor", Edit, Allow, kind: PermissionTargetKind.ContentType, key: "faqs")], new PermissionRequest(Edit));
        yield return Case("Widget rule", false, [Rule("Editor", Edit, Allow), Rule("Editor", Edit, Deny, kind: PermissionTargetKind.Widget, key: "richtext")],
            new PermissionRequest(Edit) { ComponentKind = PermissionTargetKind.Widget, ComponentKey = "RichText" });
        yield return Case("A page type rule is not a widget rule", true, [Rule("Editor", Edit, Allow), Rule("Editor", Edit, Deny, kind: PermissionTargetKind.PageType, key: "RichText")],
            new PermissionRequest(Edit) { ComponentKind = PermissionTargetKind.Widget, ComponentKey = "RichText" });

        // Scope, then holder, then Deny, on one target.
        yield return Case("Site beats tenant", true, [Rule("Editor", Edit, Deny, PermissionRuleScope.Tenant, Tenant), Rule("Editor", Edit, Allow, PermissionRuleScope.Site, Site)]);
        yield return Case("Tenant beats system", false, [Rule("Editor", Edit, Allow), Rule("Editor", Edit, Deny, PermissionRuleScope.Tenant, Tenant)]);
        yield return Case("Another tenant's rule is ignored", false, [Rule("Editor", Edit, Allow, PermissionRuleScope.Tenant, OtherTenant)]);
        yield return Case("Another site's rule is ignored", false, [Rule("Editor", Edit, Allow, PermissionRuleScope.Site, OtherSite)]);
        yield return Case("No site or tenant: only system rules", false, [Rule("Editor", Edit, Allow, PermissionRuleScope.Site, Site),
            Rule("Editor", Edit, Allow, PermissionRuleScope.Tenant, Tenant)], noScope: true);
        yield return Case("A role beats Everyone", true, [Rule(PermissionHolders.Everyone, Edit, Deny), Rule("editor", Edit, Allow)]);
        yield return Case("Signed-in beats Everyone", true, [Rule(PermissionHolders.Everyone, Edit, Deny), Rule(PermissionHolders.SignedIn, Edit, Allow)], subject: Member);
        yield return Case("A role beats Signed-in", false, [Rule(PermissionHolders.SignedIn, Edit, Allow), Rule("Editor", Edit, Deny)]);
        yield return Case("Target before holder", false, [Rule("Editor", Edit, Allow), Rule(PermissionHolders.Everyone, Edit, Deny, node: Item)]);
        yield return Case("Scope before holder", true, [Rule("Editor", Edit, Deny), Rule(PermissionHolders.Everyone, Edit, Allow, PermissionRuleScope.Site, Site)]);
        yield return Case("Deny beats Allow", false, [Rule("Editor", Edit, Allow), Rule("Editor", Edit, Deny)]);
        yield return Case("* counts as the permission", false, [Rule("Editor", Edit, Allow), Rule("Editor", ContentPermissions.All, Deny)]);
        yield return Case("* allows", true, [Rule("Editor", ContentPermissions.All, Allow)]);
        yield return Case("Permission keys ignore case", true, [Rule("Editor", "CONTENT.EDIT", Allow)]);
        yield return Case("Another permission's rule is ignored", false, [Rule("Editor", ContentPermissions.Publish, Allow)]);

        // Holders.
        yield return Case("A role not held is ignored", false, [Rule("Admin", Edit, Allow)]);
        yield return Case("Signed-in doesn't hold for a visitor", false, [Rule(PermissionHolders.SignedIn, Edit, Allow)], subject: PermissionSubject.Anonymous);
        yield return Case("Everyone holds for a visitor", true, [Rule(PermissionHolders.Everyone, Edit, Allow)], subject: PermissionSubject.Anonymous);

        // Conditions.
        yield return Case("Own content: the creator", true, [Rule("Editor", Edit, Allow, own: true)], EditFaq with { CreatedBy = "U1" });
        yield return Case("Own content: someone else's", false, [Rule("Editor", Edit, Allow, own: true)], EditFaq with { CreatedBy = "u9" });
        yield return Case("Own content: a visitor owns nothing", false, [Rule(PermissionHolders.Everyone, Edit, Allow, own: true)], EditFaq with { CreatedBy = null },
            PermissionSubject.Anonymous);
        yield return Case("Culture matches", true, [Rule("Editor", Edit, Allow, culture: "FR")], EditFaq with { Culture = "fr" });
        yield return Case("Culture differs", false, [Rule("Editor", Edit, Allow, culture: "fr")], EditFaq with { Culture = "es" });
        yield return Case("An empty culture is the default", true, [Rule("Editor", Edit, Allow, culture: "")]);
        yield return Case("Segment matches", true, [Rule("Editor", Edit, Allow, segment: "vip")], EditFaq with { Segment = "vip" });
        yield return Case("Segment differs", false, [Rule("Editor", Edit, Allow, segment: "vip")]);
        yield return Case("State matches", true, [Rule("Editor", Edit, Allow, state: ContentVersionState.Draft)], EditFaq with { State = ContentVersionState.Draft });
        yield return Case("State differs", false, [Rule("Editor", Edit, Allow, state: ContentVersionState.Draft)], EditFaq with { State = ContentVersionState.Published });
        yield return Case("A rule whose condition fails lets a wider one decide", true, [Rule("Editor", Edit, Allow),
            Rule("Editor", Edit, Deny, node: Item, culture: "fr")], EditFaq with { Culture = "es" });

        // No rule.
        yield return Case("Published content is public", true, [], new PermissionRequest(ContentPermissions.View) { State = ContentVersionState.Published },
            PermissionSubject.Anonymous);
        yield return Case("A draft is not", false, [], new PermissionRequest(ContentPermissions.View) { State = ContentVersionState.Draft });
        yield return Case("Nothing else is", false, [], EditFaq with { State = ContentVersionState.Published });
        yield return Case("A rule can hide published content", false, [Rule(PermissionHolders.Everyone, ContentPermissions.View, Deny, node: Item)],
            new PermissionRequest(ContentPermissions.View) { NodeId = Item, State = ContentVersionState.Published }, PermissionSubject.Anonymous);
    }

    [TestCaseSource(nameof(Cases))]
    public void Evaluate(PermissionRuleDTO[] rules, PermissionRequest request, PermissionSubject subject, Guid? tenant, Guid? site, bool allowed)
        => Assert.That(new PermissionRuleSet(rules).Evaluate(subject, request, tenant, site).Allowed, Is.EqualTo(allowed));

    [Test]
    public void Evaluate_NamesTheRuleThatDecided()
    {
        var first = Rule("Editor", Edit, Allow);
        var second = Rule("Editor", Edit, Allow);
        var deny = Rule("Editor", Edit, Deny, node: Item);
        var set = new PermissionRuleSet([second, deny, first]);

        Assert.Multiple(() =>
        {
            Assert.That(set.Count, Is.EqualTo(3));
            Assert.That(set.Evaluate(Editor, EditFaq, Tenant, Site), Is.EqualTo(new PermissionDecision(false, PermissionDecisionReason.Rule, deny)));
            Assert.That(set.Evaluate(Editor, new PermissionRequest(Edit), Tenant, Site), Is.EqualTo(new PermissionDecision(true, PermissionDecisionReason.Rule, first)));
            Assert.That(PermissionRuleSet.Empty.Evaluate(Editor, new PermissionRequest(Edit), null, null).Reason, Is.EqualTo(PermissionDecisionReason.NoRule));
        });
    }

    [Test]
    public void Evaluate_APermissionOutsideTheLimit_IsDenied_BeforeAnyRule()
    {
        var rules = new PermissionRuleSet([Rule("Editor", Edit, Allow)]);
        var limited = Editor with { Limit = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ContentPermissions.View } };
        var admin = new PermissionSubject("a", new HashSet<string>(), true, true) { Limit = limited.Limit };

        Assert.Multiple(() =>
        {
            Assert.That(rules.Evaluate(limited, EditFaq, Tenant, Site), Is.EqualTo(new PermissionDecision(false, PermissionDecisionReason.TokenLimit)));
            Assert.That(rules.Evaluate(admin, EditFaq, Tenant, Site).Reason, Is.EqualTo(PermissionDecisionReason.TokenLimit));
            Assert.That(rules.Evaluate(admin, new PermissionRequest(ContentPermissions.View), Tenant, Site).Reason,
                Is.EqualTo(PermissionDecisionReason.SystemAdmin));
            Assert.That(rules.Evaluate(Editor, EditFaq, Tenant, Site).Allowed, Is.True);
            Assert.That(new PermissionEvaluator(admin, rules, Tenant, Site).IsUnrestricted, Is.False);
        });
    }

    [Test]
    public void Evaluate_ASystemAdmin_IsNeverChecked()
    {
        var admin = Editor with { IsSystemAdmin = true };
        var set = new PermissionRuleSet([Rule(PermissionHolders.Everyone, ContentPermissions.All, Deny)]);

        Assert.That(set.Evaluate(admin, EditFaq, Tenant, Site), Is.EqualTo(new PermissionDecision(true, PermissionDecisionReason.SystemAdmin)));
    }

    [Test]
    public void ItemRulesFor_TheSubjectsItemRulesForThePermissionOrEverything()
    {
        var mine = Rule("editor", Edit, Allow, node: Item);
        var all = Rule("Everyone", ContentPermissions.All, Deny, node: Parent);
        var set = new PermissionRuleSet([
            mine, all,
            Rule("Editor", ContentPermissions.View, Allow, node: Item),
            Rule("Admin", Edit, Allow, node: Item),
            Rule("Editor", Edit, Allow),
        ]);

        Assert.Multiple(() =>
        {
            Assert.That(set.ItemRulesFor(Editor, "CONTENT.EDIT"), Is.EquivalentTo(new[] { mine, all }));
            Assert.That(() => set.ItemRulesFor(null!, Edit), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionRuleSet(null!), Throws.ArgumentNullException);
            Assert.That(() => PermissionRuleSet.Empty.Evaluate(null!, EditFaq, null, null), Throws.ArgumentNullException);
            Assert.That(() => PermissionRuleSet.Empty.Evaluate(Editor, null!, null, null), Throws.ArgumentNullException);
        });
    }
}
