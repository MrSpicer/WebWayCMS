using System.Security.Claims;

using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;
using WebWayCMS.TagHelpers;

namespace WebWayCMS.Core.Tests;

/// <summary>What the admin shows a user: types and items they may view, and the form fields they may see and change.</summary>
[TestFixture]
public class AdminContentControllerReadTests
{
    private static readonly Guid Item = Guid.NewGuid();
    private MvcHarness _harness = null!;
    private RoleGate _gate = null!;
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _handler = null!;
    private IItemPermissions _items = null!;
    private IPermissionService _permissions = null!;
    private IContentFieldAccess _fields = null!;

    /// <summary>A form with a field that can't be set from outside.</summary>
    private sealed class FixedUpsert
    {
        public string? Name { get; set; }

        public string Fixed => "fixed";
    }

    [SetUp]
    public void SetUp()
    {
        _harness = new MvcHarness();
        _gate = new RoleGate(() => _harness.User);
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.ContentType.Returns("ct");
        _handler.IsContentType.Returns(true);
        _handler.IndexViewPath.Returns("~/Index.cshtml");
        _handler.UpsertViewPath.Returns("~/Upsert.cshtml");
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);
        _handler.CreateEmptyUpsertViewModel().Returns(_ => new FakeUpsert());
        _handler.GetUpsertViewModelAsync(Item, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => new FakeUpsert { Name = "stored" });
        _handler.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true, null, NodeId: Item));
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _registry.GetHandler("ct").Returns(_handler);
        _registry.All.Returns([_handler]);
        _items = Substitute.For<IItemPermissions>();
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Data.Models.ContentVersionState?>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _items.AllowsVersionAsync(Arg.Any<ClaimsPrincipal?>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckAsync(Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
        _fields = Substitute.For<IContentFieldAccess>();
        _fields.ForFormAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Type>(), Arg.Any<CancellationToken>()).Returns(ContentFormFieldAccess.Open);
    }

    private AdminContentController Controller(
        bool services = true, IContentVariantScope? variants = null, ISiteContext? site = null, params string[] roles)
    {
        var controller = services
            ? new AdminContentController(_registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(_registry)),
                lifecycle: _gate, variantScope: variants, siteContext: site, items: _items, permissions: _permissions, fields: _fields)
            : new AdminContentController(_registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(_registry)),
                lifecycle: _gate);
        _harness.Configure(controller, roles.Length == 0 ? ["Admin"] : roles);
        return controller;
    }

    [Test]
    public async Task ATypeThatIsNotContent_NeedsViewOnTheType()
    {
        _handler.IsContentType.Returns(false);
        _handler.HasSecondaryApiList.Returns(true);
        _permissions.CheckAsync(Arg.Any<PermissionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.NoRule));
        var controller = Controller();

        Assert.Multiple(async () =>
        {
            Assert.That(await controller.Index("ct", default), Is.InstanceOf<ForbidResult>());
            Assert.That(await controller.Create("ct", default), Is.InstanceOf<ForbidResult>());
            Assert.That(await controller.Edit("ct", Item, default), Is.InstanceOf<ForbidResult>());
            Assert.That(await controller.ApiList("ct", default), Is.InstanceOf<ForbidResult>());
            Assert.That(await controller.SecondaryApiList("ct", "k", default), Is.InstanceOf<ForbidResult>());
        });
        await _permissions.Received().CheckAsync(
            Arg.Is<PermissionRequest>(r => r.Permission == ContentPermissions.View && r.ContentType == "ct"), Arg.Any<CancellationToken>());
        await _fields.DidNotReceiveWithAnyArgs().ForFormAsync(default!, default, default!, default);
    }

    [Test]
    public async Task ATypeThatIsNotContent_ViewAllowed_OrNoPermissionService_Shows()
    {
        _handler.IsContentType.Returns(false);

        Assert.Multiple(async () =>
        {
            Assert.That(await Controller().Index("ct", default), Is.InstanceOf<ViewResult>());
            Assert.That(await Controller(services: false).Index("ct", default), Is.InstanceOf<ViewResult>());
            Assert.That(await Controller().Edit("ct", Item, default), Is.InstanceOf<ViewResult>());
        });
    }

    [Test]
    public async Task AnItemTheUserMayNotView_IsNotFound()
    {
        _handler.SupportsVersionHistory.Returns(true);
        _items.AllowsAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Item, null, Arg.Any<CancellationToken>()).Returns(false);
        _items.AllowsVersionAsync(Arg.Any<ClaimsPrincipal?>(), ContentPermissions.View, Item, Arg.Any<CancellationToken>()).Returns(false);
        var controller = Controller();

        Assert.Multiple(async () =>
        {
            Assert.That(await controller.Edit("ct", Item, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await controller.VersionHistory("ct", Item, null, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await controller.VersionRestoreEdit("ct", Guid.NewGuid(), Item, default), Is.InstanceOf<NotFoundResult>());
            Assert.That(await controller.Index("ct", default), Is.InstanceOf<ViewResult>(), "a content list is filtered, not refused");
        });
        await _handler.DidNotReceiveWithAnyArgs().GetUpsertViewModelAsync(default, default!, default);
        await _handler.DidNotReceiveWithAnyArgs().GetRestoreVersionViewModelAsync(default, default);
    }

    [Test]
    public async Task AnItemTheUserMayView_OrNoItemService_Shows()
    {
        _handler.SupportsVersionHistory.Returns(true);
        _handler.GetRestoreVersionViewModelAsync(Item, Arg.Any<CancellationToken>()).Returns(new FakeUpsert());

        Assert.Multiple(async () =>
        {
            Assert.That(await Controller().Edit("ct", Item, default), Is.InstanceOf<ViewResult>());
            Assert.That(await Controller(services: false).Edit("ct", Item, default), Is.InstanceOf<ViewResult>());
            Assert.That(await Controller().VersionRestoreEdit("ct", Guid.NewGuid(), Item, default), Is.InstanceOf<ViewResult>());
            Assert.That(await Controller(services: false).VersionRestoreEdit("ct", Guid.NewGuid(), Item, default), Is.InstanceOf<ViewResult>());
        });
    }

    [Test]
    public async Task Create_WhoMayNotCreate_IsForbidden()
    {
        _gate.Allow("ct", ["Admin"]);

        Assert.That(await Controller(roles: "Viewer").Create("ct", default), Is.InstanceOf<ForbidResult>());
    }

    [Test]
    public async Task Forms_HideWhatMayNotBeViewed_AndLockWhatMayNotBeEdited()
    {
        _fields.ForFormAsync("ct", Item, typeof(FakeUpsert), Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess(["Name"], ["Other"]));
        _fields.ForFormAsync("ct", null, typeof(FakeUpsert), Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess([], ["Name"]));

        var edit = (ViewResult)await Controller().Edit("ct", Item, default);
        var create = (ViewResult)await Controller().Create("ct", default);

        Assert.Multiple(() =>
        {
            Assert.That(edit.ViewData[FormFieldsTagHelper.ExcludedPropertiesViewDataKey], Is.EqualTo(new[] { "Name" }));
            Assert.That(edit.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey], Is.EqualTo(new[] { "Other" }));
            Assert.That(create.ViewData.ContainsKey(FormFieldsTagHelper.ExcludedPropertiesViewDataKey), Is.False);
            Assert.That(create.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey], Is.EqualTo(new[] { "Name" }));
        });
    }

    [Test]
    public async Task Forms_InATranslation_LockTheDefaultsFieldsAndTheReadOnlyOnes()
    {
        var variants = new ContentVariantScope();
        using var _ = variants.Use(new ContentVariant("fr", null));
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en", true, 0), new SiteCultureInfo("fr", false, 1)]);
        _handler.GetDefaultOwnedFieldsAsync(Item, typeof(FakeUpsert), Arg.Any<CancellationToken>()).Returns(["Shared"]);
        _fields.ForFormAsync("ct", Item, typeof(FakeUpsert), Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess([], ["Name"]));
        var controller = Controller(variants: variants, site: site);
        controller.ControllerContext.HttpContext.Request.Path = "/wadmin/ct/edit";

        var edit = (ViewResult)await controller.Edit("ct", Item, default);

        Assert.That(edit.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey], Is.EqualTo(new[] { "Shared", "Name" }));
    }

    [Test]
    public async Task EditPost_KeepsTheStoredValuesOfHiddenFields()
    {
        _fields.ForFormAsync("ct", Item, typeof(FakeUpsert), Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess(["Name"], []));
        object? saved = null;
        _handler.SaveUpsertAsync(Arg.Do<object>(m => saved = m), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true, null, NodeId: Item));

        await Controller().EditPost("ct", Item, default);

        Assert.That(((FakeUpsert)saved!).Name, Is.EqualTo("stored"));
    }

    [Test]
    public async Task EditPost_LeavesTheFormAlone_WhenNothingIsHiddenOrThereIsNothingStored()
    {
        object? saved = null;
        _handler.SaveUpsertAsync(Arg.Do<object>(m => saved = m), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true, null, NodeId: Item));
        var other = Guid.NewGuid();
        _fields.ForFormAsync("ct", other, typeof(FakeUpsert), Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess(["Name"], []));
        _handler.GetUpsertViewModelAsync(other, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns((object?)null);

        await Controller().EditPost("ct", Item, default);
        Assert.That(((FakeUpsert)saved!).Name, Is.Null, "nothing hidden");
        await Controller().EditPost("ct", other, default);
        Assert.That(((FakeUpsert)saved!).Name, Is.Null, "nothing stored");
        await Controller().EditPost("ct", null, default);
        await Controller().EditPost("ct", Guid.Empty, default);
        await Controller(services: false).EditPost("ct", Item, default);
        _handler.IsContentType.Returns(false);
        await Controller().EditPost("ct", Item, default);
        Assert.That(((FakeUpsert)saved!).Name, Is.Null, "a new item, or no field service, or a type that is not content");
    }

    [Test]
    public async Task EditPost_AStoredFormOfAnotherType_OrAFieldThatCantBeSet_IsLeftAlone()
    {
        _fields.ForFormAsync("ct", Item, Arg.Any<Type>(), Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess(["Name", "Fixed"], []));
        _handler.CreateEmptyUpsertViewModel().Returns(_ => new FixedUpsert());
        _handler.GetUpsertViewModelAsync(Item, Arg.Any<Microsoft.AspNetCore.Http.IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new FixedUpsert { Name = "stored" }, new FakeUpsert { Name = "other" });
        var saved = new List<object>();
        _handler.SaveUpsertAsync(Arg.Do<object>(saved.Add), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true, null, NodeId: Item));

        await Controller().EditPost("ct", Item, default);
        await Controller().EditPost("ct", Item, default);

        Assert.Multiple(() =>
        {
            Assert.That(((FixedUpsert)saved[0]).Name, Is.EqualTo("stored"));
            Assert.That(((FixedUpsert)saved[1]).Name, Is.Null);
        });
    }

    [Test]
    public async Task EditPost_ARerenderedForm_HidesAndLocksToo()
    {
        _fields.ForFormAsync("ct", Item, typeof(FakeUpsert), Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess([], ["Name"]));
        var controller = Controller();
        controller.ModelState.AddModelError("x", "bad");

        var view = (ViewResult)await controller.EditPost("ct", Item, default);

        Assert.That(view.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey], Is.EqualTo(new[] { "Name" }));
    }

    private IAdminRegistryHandler Widgets(string? itemType, IActionResult form)
    {
        var registry = Substitute.For<IAdminRegistryHandler>();
        registry.ItemContentType.Returns(itemType);
        registry.GetFormAsync("Hero", "{}", null, null, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(form);
        var widgets = Substitute.For<IAdminCrudHandler>();
        widgets.ContentType.Returns("widgets");
        widgets.RegistryHandler.Returns(registry);
        _registry.GetHandler("widgets").Returns(widgets);
        return registry;
    }

    private static PartialViewResult Partial() => new()
    {
        ViewData = new Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary(
            new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary()),
    };

    [Test]
    public async Task RegistryForm_LeavesOutAndLocksTheSettingsOfTheItemsComponent()
    {
        var form = Partial();
        Widgets("contentzoneitems", form);
        _fields.ForSettingsAsync("contentzoneitems", Item, "Hero", Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess(["Secret"], ["Heading"]));
        _fields.ForSettingsAsync("contentzoneitems", null, "Hero", Arg.Any<CancellationToken>()).Returns(ContentFormFieldAccess.Open);

        var edited = await Controller().RegistryForm("widgets", "Hero", "{}", itemId: Item);
        var added = (PartialViewResult)await Controller().RegistryForm("widgets", "Hero", "{}", itemId: Guid.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(edited, Is.SameAs(form));
            Assert.That(form.ViewData[FormFieldsTagHelper.ExcludedPropertiesViewDataKey], Is.EqualTo(new[] { "Secret" }));
            Assert.That(form.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey], Is.EqualTo(new[] { "Heading" }));
        });
        await _fields.Received(1).ForSettingsAsync("contentzoneitems", null, "Hero", Arg.Any<CancellationToken>());
        Assert.That(added, Is.SameAs(form));
    }

    [Test]
    public async Task RegistryForm_ANewItemInAZone_IsAskedUnderTheZone()
    {
        var zone = Guid.NewGuid();
        var form = Partial();
        Widgets("contentzoneitems", form);
        _fields.ForNewItemSettingsAsync("contentzoneitems", zone, "Hero", Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess([], ["Heading"]));
        _fields.ForSettingsAsync("contentzoneitems", null, "Hero", Arg.Any<CancellationToken>()).Returns(ContentFormFieldAccess.Open);

        await Controller().RegistryForm("widgets", "Hero", "{}", zoneId: zone);
        Assert.That(form.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey], Is.EqualTo(new[] { "Heading" }));

        await Controller().RegistryForm("widgets", "Hero", "{}", zoneId: Guid.Empty);
        await _fields.Received(1).ForSettingsAsync("contentzoneitems", null, "Hero", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RegistryForm_OfNoComponent_NotAPartial_OrWithoutTheService_IsLeftAlone()
    {
        Widgets(null, Partial());
        await Controller().RegistryForm("widgets", "Hero", "{}");
        Widgets("contentzoneitems", new NotFoundResult());
        await Controller().RegistryForm("widgets", "Hero", "{}");
        var form = Partial();
        Widgets("contentzoneitems", form);
        await Controller(services: false).RegistryForm("widgets", "Hero", "{}");

        await _fields.DidNotReceiveWithAnyArgs().ForSettingsAsync(default!, default, default!, default);
        Assert.That(form.ViewData.ContainsKey(FormFieldsTagHelper.ExcludedPropertiesViewDataKey), Is.False);
    }

    [Test]
    public async Task RegistryForm_NothingHiddenOrLocked_SetsNothing()
    {
        var form = Partial();
        Widgets("contentzoneitems", form);
        _fields.ForSettingsAsync("contentzoneitems", Item, "Hero", Arg.Any<CancellationToken>()).Returns(ContentFormFieldAccess.Open);

        await Controller().RegistryForm("widgets", "Hero", "{}", itemId: Item);

        Assert.That(form.ViewData.Keys, Is.Empty);
    }

    [Test]
    public async Task Edit_LeavesOutTheHiddenSettingsOfTheItemsComponent()
    {
        var edit = (ViewResult)await Controller().Edit("ct", Item, default);

        await _fields.Received(1).HideSettingsAsync("ct", Item, edit.Model!, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task AnOldVersionsForm_FollowsTheFieldRulesOfTheVersionsOwnItem()
    {
        var version = Guid.NewGuid();
        _handler.SupportsVersionHistory.Returns(true);
        _handler.GetRestoreVersionViewModelAsync(version, Arg.Any<CancellationToken>()).Returns(new FakeUpsert());
        _items.NodeOfVersionAsync(version, Arg.Any<CancellationToken>()).Returns(Item);
        _fields.ForFormAsync("ct", Item, typeof(FakeUpsert), Arg.Any<CancellationToken>()).Returns(new ContentFormFieldAccess(["Hidden"], ["Name"]));

        // The URL may name any node.
        var form = (ViewResult)await Controller().VersionRestoreEdit("ct", Guid.NewGuid(), version, default);

        Assert.Multiple(() =>
        {
            Assert.That(form.ViewData[FormFieldsTagHelper.ExcludedPropertiesViewDataKey], Is.EqualTo(new[] { "Hidden" }));
            Assert.That(form.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey], Is.EqualTo(new[] { "Name" }));
        });
        await _fields.Received(1).HideSettingsAsync("ct", Item, Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task AnOldVersionsForm_ShowsTheCurrentValueOfALockedField_SoTheSaveIsNotRefused()
    {
        _handler.SupportsVersionHistory.Returns(true);
        _handler.GetRestoreVersionViewModelAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => new FakeUpsert { Name = "old" });
        _fields.ForFormAsync("ct", Item, typeof(FakeUpsert), Arg.Any<CancellationToken>())
            .Returns(ContentFormFieldAccess.Open, new ContentFormFieldAccess([], ["Name"]));

        var open = (ViewResult)await Controller().VersionRestoreEdit("ct", Item, Guid.NewGuid(), default);
        var locked = (ViewResult)await Controller().VersionRestoreEdit("ct", Item, Guid.NewGuid(), default);

        Assert.Multiple(() =>
        {
            Assert.That(((FakeUpsert)open.Model!).Name, Is.EqualTo("old"));
            Assert.That(((FakeUpsert)locked.Model!).Name, Is.EqualTo("stored"));
        });
    }
}
