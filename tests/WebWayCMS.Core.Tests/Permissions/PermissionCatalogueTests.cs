using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Pages;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>What the permission catalogue offers and which declarations stop the startup.</summary>
[TestFixture]
public class PermissionCatalogueTests
{
    private IContentTypeRegistry _types = null!;
    private IContentWriteHandlerRegistry _handlers = null!;
    private IWidgetRegistry _widgets = null!;
    private IPageControllerRegistry _pages = null!;

    [SetUp]
    public void SetUp()
    {
        _types = Substitute.For<IContentTypeRegistry>();
        _types.All.Returns(new List<ContentTypeDescriptor>
        {
            new("faqs", typeof(FixtureFaqDTO)),
            new("plain", typeof(FixtureFaqDTO), displayName: "Plain items"),
            new("bare", typeof(FixtureFaqDTO)),
        });
        var faqs = Substitute.For<IContentWriteHandler>();
        faqs.DisplayName.Returns("FAQs");
        faqs.CreateEmptyUpsertViewModel().Returns(new PermissionFieldsUpsert());
        _handlers = Substitute.For<IContentWriteHandlerRegistry>();
        _handlers.GetHandler(Arg.Any<string>()).Returns((IContentWriteHandler?)null);
        _handlers.GetHandler("faqs").Returns(faqs);
        _widgets = Substitute.For<IWidgetRegistry>();
        _widgets.GetAllComponentsAsync(Arg.Any<CancellationToken>()).Returns(new List<WidgetRegistrationInfo>
        {
            new() { Name = "RichText", DisplayName = "Rich text" },
            new() { Name = "Article", DisplayName = "article" },
        });
        _pages = Substitute.For<IPageControllerRegistry>();
        _pages.GetAllControllersAsync(Arg.Any<CancellationToken>()).Returns(new List<PageControllerInfo>
        {
            new() { Name = "GenericPage", DisplayName = "Generic page" },
        });
    }

    private PermissionCatalogue Catalogue(IEnumerable<PermissionDefinition>? declared = null, IEnumerable<PermissionDefaultRule>? rules = null)
        => new(declared ?? [Named("users.manage")], rules ?? [], _types, _handlers, _widgets, _pages);

    private static PermissionDefinition Named(string key, string module = "Accounts") => new(key, key, PermissionKind.Named, module);

    [Test]
    public void Permissions_AreTheContentActionsThenTheNamedOnes()
    {
        var catalogue = Catalogue([Named("users.manage"), Named("mcp.use", "Mcp")]);
        Assert.Multiple(() =>
        {
            Assert.That(catalogue.Permissions.Take(15), Is.EqualTo(ContentPermissions.Definitions));
            Assert.That(catalogue.Permissions.Skip(15).Select(p => p.Key), Is.EqualTo(new[] { "users.manage", "mcp.use" }));
            Assert.That(catalogue.Find("MCP.USE")!.Module, Is.EqualTo("Mcp"));
            Assert.That(catalogue.Find(ContentPermissions.Edit)!.Kind, Is.EqualTo(PermissionKind.ContentAction));
            Assert.That(catalogue.Find("nothing"), Is.Null);
            Assert.That(catalogue.Find(null), Is.Null);
        });
    }

    [Test]
    public void DefaultRules_AreKept()
    {
        PermissionDefaultRule[] rules =
        [
            new("Admin", ContentPermissions.All),
            new("Editor", "users.manage", PermissionEffect.Deny),
            new("Editor", ContentPermissions.Edit, TargetKind: PermissionTargetKind.Field, TargetKey: "faqs/title"),
        ];
        Assert.That(Catalogue(rules: rules).DefaultRules, Is.EqualTo(rules));
    }

    [Test]
    public void ADeclarationThatIsNotValid_StopsTheStartup()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => Catalogue([new PermissionDefinition("x.do", "X", PermissionKind.ContentAction, "M")]),
                Throws.InvalidOperationException.With.Message.Contains("only the kernel declares those"));
            Assert.That(() => Catalogue([Named("users.manage"), Named("USERS.MANAGE", "Other")]),
                Throws.InvalidOperationException.With.Message.EqualTo("Permission 'USERS.MANAGE' is declared twice (Accounts and Other)."));
            Assert.That(() => Catalogue([Named(ContentPermissions.Edit)]), Throws.InvalidOperationException);
            Assert.That(() => Catalogue(rules: [new("Editor", "nothing.declared")]),
                Throws.InvalidOperationException.With.Message.Contains("which nothing declares"));
            Assert.That(() => Catalogue(rules: [new("Editor", ContentPermissions.View, TargetKind: PermissionTargetKind.Item)]),
                Throws.InvalidOperationException.With.Message.Contains("default rules are role rules"));
            Assert.That(() => Catalogue(rules: [new("Editor", ContentPermissions.View, TargetKind: PermissionTargetKind.Field, TargetKey: "title")]),
                Throws.InvalidOperationException.With.Message.Contains("is not valid"));
        });
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionCatalogue(null!, [], _types, _handlers, _widgets, _pages), Throws.ArgumentNullException);
            Assert.That(() => new PermissionCatalogue([], null!, _types, _handlers, _widgets, _pages), Throws.ArgumentNullException);
            Assert.That(() => new PermissionCatalogue([], [], null!, _handlers, _widgets, _pages), Throws.ArgumentNullException);
            Assert.That(() => new PermissionCatalogue([], [], _types, null!, _widgets, _pages), Throws.ArgumentNullException);
            Assert.That(() => new PermissionCatalogue([], [], _types, _handlers, null!, _pages), Throws.ArgumentNullException);
            Assert.That(() => new PermissionCatalogue([], [], _types, _handlers, _widgets, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task GetTargetsAsync_ListsEverythingTypesFieldsWidgetsAndPageTypes()
    {
        var targets = await Catalogue().GetTargetsAsync();

        Assert.That(targets, Is.EqualTo(new PermissionTarget[]
        {
            new(PermissionTargetKind.Everything, null, "Everything"),
            new(PermissionTargetKind.ContentType, "faqs", "FAQs"),
            new(PermissionTargetKind.Field, "faqs/title", "Title", "faqs"),
            new(PermissionTargetKind.Field, "faqs/bodyText", "BodyText", "faqs"),
            new(PermissionTargetKind.Field, "faqs/relatedFaq", "RelatedFaq", "faqs"),
            new(PermissionTargetKind.Field, "faqs/pickedFaq", "Picked FAQ", "faqs"),
            new(PermissionTargetKind.ContentType, "plain", "Plain items"),
            new(PermissionTargetKind.ContentType, "bare", "Fixture Faq"),
            new(PermissionTargetKind.Widget, "Article", "article"),
            new(PermissionTargetKind.Widget, "RichText", "Rich text"),
            new(PermissionTargetKind.PageType, "GenericPage", "Generic page"),
        }));
    }

    [Test]
    public async Task GetTargetsAsync_ListsTheSettingsOfEachWidgetAndPageType_AfterIt()
    {
        _widgets.GetAllComponentsAsync(Arg.Any<CancellationToken>()).Returns(new List<WidgetRegistrationInfo>
        {
            new() { Name = "Hero", DisplayName = "Hero", ConfigurationTypeName = typeof(FixtureWidgetSettings).AssemblyQualifiedName },
            new() { Name = "Unknown", DisplayName = "Unknown", ConfigurationTypeName = "No.Such.Type, NoSuchAssembly" },
        });
        _pages.GetAllControllersAsync(Arg.Any<CancellationToken>()).Returns(new List<PageControllerInfo>
        {
            new() { Name = "Landing", DisplayName = "Landing", ConfigurationType = typeof(FixtureWidgetSettings) },
        });

        var targets = (await Catalogue().GetTargetsAsync())
            .Where(t => t.Kind is PermissionTargetKind.Widget or PermissionTargetKind.PageType || t.ContentType is "Hero" or "Landing");

        Assert.That(targets, Is.EqualTo(new PermissionTarget[]
        {
            new(PermissionTargetKind.Widget, "Hero", "Hero"),
            new(PermissionTargetKind.Field, "Hero/heading", "Heading", "Hero"),
            new(PermissionTargetKind.Field, "Hero/secret", "Secret", "Hero"),
            new(PermissionTargetKind.Field, "Hero/count", "Count", "Hero"),
            new(PermissionTargetKind.Widget, "Unknown", "Unknown"),
            new(PermissionTargetKind.PageType, "Landing", "Landing"),
            new(PermissionTargetKind.Field, "Landing/heading", "Heading", "Landing"),
            new(PermissionTargetKind.Field, "Landing/secret", "Secret", "Landing"),
            new(PermissionTargetKind.Field, "Landing/count", "Count", "Landing"),
        }));
    }
}
