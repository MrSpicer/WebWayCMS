using System.Security.Claims;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>The settings of an item's component a user may not see or change, kept from the stored item, and usable components.</summary>
[TestFixture]
public class ContentFieldAccessSettingsTests
{
    private const string Items = "contentzoneitems";
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Guid Page = Guid.NewGuid();
    private IPermissionService _permissions = null!;
    private IContentAncestry _ancestry = null!;
    private IContentActorContext _actors = null!;
    private FixtureComponentDescriber _describer = null!;
    private List<PermissionRequest> _asked = null!;
    private HashSet<(string Permission, string? Field, string? Key)> _refused = null!;

    [SetUp]
    public void SetUp()
    {
        _asked = [];
        _refused = [(ContentPermissions.View, "secret", null), (ContentPermissions.Edit, "secret", null), (ContentPermissions.Edit, "heading", null)];
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckManyAsync(Arg.Any<IReadOnlyList<PermissionRequest>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var requests = call.Arg<IReadOnlyList<PermissionRequest>>();
            _asked.AddRange(requests);
            return requests.Select(r => new PermissionDecision(
                !_refused.Contains((r.Permission, r.Field, null)) && !_refused.Contains((r.Permission, r.Field, r.ComponentKey)),
                PermissionDecisionReason.Rule)).ToList();
        });
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescribeAsync(Item, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new ContentItemFacts("u9", ContentVersionState.Draft, [Page]));
        _ancestry.AncestorsAsync(Page, Arg.Any<CancellationToken>()).Returns([Guid.Empty]);
        _actors = Substitute.For<IContentActorContext>();
        _actors.Current.Returns(new ContentActor(Guid.NewGuid(),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Cookies")), false));
        _describer = new FixtureComponentDescriber();
    }

    private ContentFieldAccess Access(IContentVariantScope? variants = null) => new(_permissions, _ancestry, _actors, variants, [_describer]);

    private void AsSystem() => _actors.Current.Returns(ContentActor.System);

    [Test]
    public async Task ForSettingsAsync_HidesAndLocksSettings_AskedOnTheComponent()
    {
        var access = await Access().ForSettingsAsync(Items, Item, "Hero");

        Assert.Multiple(() =>
        {
            Assert.That(access.Hidden, Is.EqualTo(new[] { "Secret" }));
            Assert.That(access.ReadOnly, Is.EqualTo(new[] { "Heading" }));
            Assert.That(_asked.All(r => r.ContentType == Items && r.ComponentKind == PermissionTargetKind.Widget
                && r.ComponentKey == "Hero" && r.NodeId == Item && r.CreatedBy == "u9"));
            Assert.That(_asked.Select(r => r.Field).Distinct(), Is.EquivalentTo(new[] { "heading", "secret", "count" }));
        });
    }

    [Test]
    public async Task ForNewItemSettingsAsync_AsksUnderTheParentAndItsParents_AsTheActorsOwn()
    {
        var access = await Access().ForNewItemSettingsAsync(Items, Page, "Hero");

        Assert.Multiple(() =>
        {
            Assert.That(access.Hidden, Is.EqualTo(new[] { "Secret" }));
            Assert.That(_asked, Is.Not.Empty);
            Assert.That(_asked.All(r => r.NodeId == null && r.CreatedBy == "u1" && r.Ancestors.SequenceEqual(new[] { Page, Guid.Empty })));
        });
    }

    [Test]
    public async Task ForSettingsAsync_IsOpen_ForTheSystem_ATypeWithoutComponents_OrAComponentWithoutSettings()
    {
        var other = await Access().ForSettingsAsync("faqs", Item, "Hero");
        _describer.SettingsType = null;
        var unknown = await Access().ForSettingsAsync(Items, Item, "Hero");
        _describer.SettingsType = typeof(FixtureWidgetSettings);
        AsSystem();
        var system = await Access().ForSettingsAsync(Items, Item, "Hero");

        Assert.Multiple(() =>
        {
            Assert.That(other, Is.SameAs(ContentFormFieldAccess.Open));
            Assert.That(unknown, Is.SameAs(ContentFormFieldAccess.Open));
            Assert.That(system, Is.SameAs(ContentFormFieldAccess.Open));
            Assert.That(_asked, Is.Empty);
            Assert.That(() => Access().ForSettingsAsync(" ", Item, "Hero"), Throws.TypeOf<ArgumentException>());
            Assert.That(() => Access().ForSettingsAsync(Items, Item, " "), Throws.TypeOf<ArgumentException>());
        });
    }

    [Test]
    public async Task HideSettingsAsync_LeavesOutWhatMayNotBeViewed()
    {
        var form = new FixtureComponentForm { Key = "Hero", Settings = "{\"heading\":\"h\",\"secret\":\"s\"}" };

        await Access().HideSettingsAsync(Items, Item, form);

        Assert.That(form.Settings, Is.EqualTo("{\"heading\":\"h\"}"));
    }

    [Test]
    public async Task HideSettingsAsync_ChangesNothing_WhenAllMayBeViewed_OrNothingDescribesTheForm()
    {
        _refused.Clear();
        var visible = new FixtureComponentForm { Key = "Hero", Settings = "{\"secret\":\"s\"}" };
        var noKey = new FixtureComponentForm { Settings = "{\"secret\":\"s\"}" };
        var otherType = new FixtureComponentForm { Key = "Hero", Settings = "{\"secret\":\"s\"}" };

        await Access().HideSettingsAsync(Items, Item, visible);
        await Access().HideSettingsAsync(Items, Item, noKey);
        await Access().HideSettingsAsync(Items, Item, new object());
        await Access().HideSettingsAsync("faqs", Item, otherType);

        Assert.Multiple(() =>
        {
            Assert.That(visible.Settings, Is.EqualTo("{\"secret\":\"s\"}"));
            Assert.That(noKey.Settings, Is.EqualTo("{\"secret\":\"s\"}"));
            Assert.That(otherType.Settings, Is.EqualTo("{\"secret\":\"s\"}"));
            Assert.That(() => Access().HideSettingsAsync(" ", Item, visible), Throws.TypeOf<ArgumentException>());
            Assert.That(() => Access().HideSettingsAsync(Items, Item, null!), Throws.TypeOf<ArgumentNullException>());
        });
    }

    [Test]
    public async Task KeepHiddenSettingsAsync_KeepsTheStoredValuesOfHiddenSettings()
    {
        var stored = new FixtureComponentForm { Key = "Hero", Settings = "{\"secret\":\"stored\",\"heading\":\"old\"}" };

        var kept = await Access().KeepHiddenSettingsAsync(Items, Item, stored, "hero", "{\"heading\":\"new\"}");

        Assert.That(kept, Is.EqualTo("{\"heading\":\"new\",\"Secret\":\"stored\"}"));
    }

    [Test]
    public async Task KeepHiddenSettingsAsync_TakesThePosted_ForAnotherComponent_NothingHidden_OrNoDescriber()
    {
        var stored = new FixtureComponentForm { Key = "Hero", Settings = "{\"secret\":\"stored\"}" };
        var other = await Access().KeepHiddenSettingsAsync(Items, Item, stored, "Banner", "{\"heading\":\"new\"}");
        var blank = await Access().KeepHiddenSettingsAsync(Items, Item, new object(), "Hero", " ");
        var otherType = await Access().KeepHiddenSettingsAsync("faqs", Item, stored, "Hero", "{\"a\":1}");
        _refused.Clear();
        var visible = await Access().KeepHiddenSettingsAsync(Items, Item, stored, "Hero", "{\"secret\":\"new\"}");

        Assert.Multiple(() =>
        {
            Assert.That(other, Is.EqualTo("{\"heading\":\"new\"}"));
            Assert.That(blank, Is.EqualTo("{}"));
            Assert.That(otherType, Is.EqualTo("{\"a\":1}"));
            Assert.That(visible, Is.EqualTo("{\"secret\":\"new\"}"));
            Assert.That(() => Access().KeepHiddenSettingsAsync(" ", Item, stored, "Hero", "{}"), Throws.TypeOf<ArgumentException>());
            Assert.That(() => Access().KeepHiddenSettingsAsync(Items, Item, null!, "Hero", "{}"), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => Access().KeepHiddenSettingsAsync(Items, Item, stored, " ", "{}"), Throws.TypeOf<ArgumentException>());
        });
    }

    [Test]
    public async Task KeepHiddenSettingsAsync_OfAForm_SetsItsSettings()
    {
        var stored = new FixtureComponentForm { Key = "Hero", Settings = "{\"secret\":\"stored\"}" };
        var form = new FixtureComponentForm { Key = "Hero", Settings = "{\"heading\":\"new\"}" };

        await Access().KeepHiddenSettingsAsync(Items, Item, stored, form);

        Assert.That(form.Settings, Is.EqualTo("{\"heading\":\"new\",\"Secret\":\"stored\"}"));
    }

    [Test]
    public async Task KeepHiddenSettingsAsync_OfAForm_ChangesNothing_WhenNothingIsKept_OrNothingDescribesIt()
    {
        _refused.Clear();
        var stored = new FixtureComponentForm { Key = "Hero", Settings = "{\"secret\":\"stored\"}" };
        var visible = new FixtureComponentForm { Key = "Hero", Settings = "{\"heading\":\"new\"}" };
        var noKey = new FixtureComponentForm { Settings = "{\"heading\":\"new\"}" };
        var otherType = new FixtureComponentForm { Key = "Hero", Settings = "{\"heading\":\"new\"}" };

        await Access().KeepHiddenSettingsAsync(Items, Item, stored, visible);
        await Access().KeepHiddenSettingsAsync(Items, Item, stored, noKey);
        await Access().KeepHiddenSettingsAsync(Items, Item, stored, new object());
        await Access().KeepHiddenSettingsAsync("faqs", Item, stored, otherType);

        Assert.Multiple(() =>
        {
            Assert.That(visible.Settings, Is.EqualTo("{\"heading\":\"new\"}"));
            Assert.That(noKey.Settings, Is.EqualTo("{\"heading\":\"new\"}"));
            Assert.That(otherType.Settings, Is.EqualTo("{\"heading\":\"new\"}"));
            Assert.That(() => Access().KeepHiddenSettingsAsync(" ", Item, stored, visible), Throws.TypeOf<ArgumentException>());
            Assert.That(() => Access().KeepHiddenSettingsAsync(Items, Item, stored, (object)null!), Throws.TypeOf<ArgumentNullException>());
        });
    }

    [Test]
    public async Task UsableComponentsAsync_KeepsThoseTheUserMayCreate_UnderTheParent()
    {
        _refused.Add((ContentPermissions.Create, null, "Banner"));
        var variants = new ContentVariantScope();
        using var _ = variants.Use(new ContentVariant("fr", null));

        var usable = await Access(variants).UsableComponentsAsync(Items, Page, ["Hero", "Banner"]);

        Assert.Multiple(() =>
        {
            Assert.That(usable, Is.EquivalentTo(new[] { "Hero" }));
            Assert.That(usable.Contains("hero"), Is.True);
            Assert.That(_asked.All(r => r.Permission == ContentPermissions.Create && r.ContentType == Items
                && r.ComponentKind == PermissionTargetKind.Widget && r.CreatedBy == "u1" && r.Culture == "fr"
                && r.Ancestors.SequenceEqual(new[] { Page, Guid.Empty })));
        });
    }

    [Test]
    public async Task UsableComponentsAsync_WithoutAParent_HasNoAncestors()
    {
        await Access().UsableComponentsAsync(Items, null, ["Hero"]);

        Assert.That(_asked.Single().Ancestors, Is.Empty);
        await _ancestry.DidNotReceiveWithAnyArgs().AncestorsAsync(default, default);
    }

    [Test]
    public async Task KnownComponentsAsync_KeepsThoseTheUserMayViewOrUse()
    {
        _refused.UnionWith([(ContentPermissions.View, null, "Banner"), (ContentPermissions.Create, null, "Hero"),
            (ContentPermissions.View, null, "Secret"), (ContentPermissions.Create, null, "Secret")]);

        var known = await Access().KnownComponentsAsync(Items, ["Hero", "Banner", "Secret"]);

        Assert.Multiple(() =>
        {
            Assert.That(known, Is.EquivalentTo(new[] { "Hero", "Banner" }));
            Assert.That(known.Contains("hero"), Is.True);
            Assert.That(_asked.All(r => r.ContentType == Items && r.ComponentKind == PermissionTargetKind.Widget && r.CreatedBy == "u1"));
        });
    }

    [Test]
    public async Task KnownComponentsAsync_IsAll_ForTheSystem_OrATypeWithoutComponents()
    {
        var otherType = await Access().KnownComponentsAsync("faqs", ["Hero"]);
        AsSystem();
        var system = await Access().KnownComponentsAsync(Items, ["Hero"]);

        Assert.Multiple(() =>
        {
            Assert.That(otherType, Is.EquivalentTo(new[] { "Hero" }));
            Assert.That(system, Is.EquivalentTo(new[] { "Hero" }));
            Assert.That(_asked, Is.Empty);
            Assert.That(() => Access().KnownComponentsAsync(" ", []), Throws.TypeOf<ArgumentException>());
            Assert.That(() => Access().KnownComponentsAsync(Items, null!), Throws.TypeOf<ArgumentNullException>());
        });
    }

    [Test]
    public async Task UsableComponentsAsync_IsAll_ForTheSystem_NoKeys_OrATypeWithoutComponents()
    {
        _refused.Add((ContentPermissions.Create, null, "Hero"));
        var otherType = await Access().UsableComponentsAsync("faqs", Page, ["Hero"]);
        var none = await Access().UsableComponentsAsync(Items, Page, []);
        AsSystem();
        var system = await Access().UsableComponentsAsync(Items, Page, ["Hero"]);

        Assert.Multiple(() =>
        {
            Assert.That(otherType, Is.EquivalentTo(new[] { "Hero" }));
            Assert.That(none, Is.Empty);
            Assert.That(system, Is.EquivalentTo(new[] { "Hero" }));
            Assert.That(_asked, Is.Empty);
            Assert.That(() => Access().UsableComponentsAsync(" ", Page, []), Throws.TypeOf<ArgumentException>());
            Assert.That(() => Access().UsableComponentsAsync(Items, Page, null!), Throws.TypeOf<ArgumentNullException>());
        });
    }
}
