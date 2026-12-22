using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin;
using WebWayCMS.Admin.Partials;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Core.Tests.Lifecycle;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Relations;
using WebWayCMS.TagHelpers;

namespace WebWayCMS.Core.Tests;

/// <summary>The edit form of a translation: the starting content of a new one, and the fields the default owns.</summary>
[TestFixture]
public class AdminContentControllerVariantTests
{
    private static readonly ContentVariant Fr = new("fr", string.Empty);

    private MvcHarness _harness = null!;
    private RoleGate _gate = null!;
    private IAdminHandlerRegistry _registry = null!;
    private IAdminCrudHandler _handler = null!;
    private ContentVariantScope _scope = null!;
    private AdminContentController _controller = null!;
    private readonly Guid _nodeId = Guid.NewGuid();
    private readonly Guid _published = Guid.NewGuid();
    private readonly Guid _latest = Guid.NewGuid();
    private readonly Guid _older = Guid.NewGuid();

    [SetUp]
    public void SetUp()
    {
        _harness = new MvcHarness();
        _gate = new RoleGate(() => _harness.User);
        _registry = Substitute.For<IAdminHandlerRegistry>();
        _handler = Substitute.For<IAdminCrudHandler>();
        _handler.ContentType.Returns("ct");
        _handler.UpsertViewPath.Returns("~/Upsert.cshtml");
        _handler.CreateEmptyUpsertViewModel().Returns(_ => new VariantStartUpsert());
        _handler.RegistryHandler.Returns((IAdminRegistryHandler?)null);
        _handler.SupportsVersionHistory.Returns(true);
        _registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);
        _registry.GetHandler("ct").Returns(_handler);
        _registry.All.Returns([_handler]);
        _scope = new ContentVariantScope();

        // The translation has no draft; the default has one (version 3), and version 2 is live.
        _handler.GetUpsertViewModelAsync(_nodeId, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => _scope.Current == ContentVariant.Default ? new VariantStartUpsert { NodeId = _nodeId } : null);
        _handler.GetVersionHistoryViewModelAsync(_nodeId, Arg.Any<CancellationToken>()).Returns(_ => new VersionHistoryViewModel
        {
            Versions =
            [
                new VersionItemViewModel { Id = _latest, Version = 3, IsLatest = true, ChangeNote = "Edited" },
                new VersionItemViewModel { Id = _published, Version = 2, IsPublished = true },
                new VersionItemViewModel { Id = _older, Version = 1 },
                new VersionItemViewModel { Id = Guid.NewGuid(), Version = 0, Culture = "fr" },
            ]
        });
        _handler.GetRestoreVersionViewModelAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => new VariantStartUpsert { NodeId = _nodeId, Title = "v" + ci.ArgAt<Guid>(0) });
        _handler.GetDefaultOwnedFieldsAsync(_nodeId, typeof(VariantStartUpsert), Arg.Any<CancellationToken>())
            .Returns(_ => _scope.Current == ContentVariant.Default ? [] : new[] { "Code" });

        _controller = new AdminContentController(_registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(_registry)),
            variantScope: _scope, lifecycle: _gate);
    }

    private async Task<(VariantStartUpsert Model, VariantStartingContentModel? Picker, ViewResult View)> EditInFrenchAsync(string? from = null)
    {
        var query = new QueryCollection(from == null
            ? new Dictionary<string, StringValues>()
            : new Dictionary<string, StringValues> { [VariantStartingContentModel.QueryKey] = from });
        _harness.Configure(_controller, ["Admin"], query);
        _controller.Request.Path = "/wadmin/ct/edit/x";
        _controller.Request.QueryString = new QueryString("?culture=fr" + (from == null ? string.Empty : "&from=" + from));
        IActionResult result;
        using (_scope.Use(Fr))
            result = await _controller.Edit("ct", _nodeId, default);
        var view = (ViewResult)result;
        return ((VariantStartUpsert)view.Model!, view.ViewData[VariantStartingContentModel.ViewDataKey] as VariantStartingContentModel, view);
    }

    [Test]
    public async Task Edit_NewTranslation_StartsFromTheLatestPublishedVersion()
    {
        var (model, picker, view) = await EditInFrenchAsync();

        Assert.Multiple(() =>
        {
            Assert.That(model.Title, Is.EqualTo("v" + _published));
            Assert.That(view.ViewData["Variant:Creating"], Is.True);
            Assert.That(picker!.Options.Select(o => o.Value), Is.EqualTo(new[]
            {
                _latest.ToString(), _published.ToString(), _older.ToString(), VariantStartingContentModel.BlankValue
            }), "the default's versions newest first, then blank; not the translation's own");
            Assert.That(picker.Options.Single(o => o.Selected).Value, Is.EqualTo(_published.ToString()));
            Assert.That(picker.Options[0].Label, Is.EqualTo("Version 3 · Current draft · Edited"));
            Assert.That(picker.Options[1].Label, Is.EqualTo("Version 2 · Published"));
            Assert.That(picker.Options[2].Label, Is.EqualTo("Version 1"));
        });
    }

    [Test]
    public async Task Edit_NewTranslation_FromTheCurrentDraft_UsesItsFormModel()
    {
        var (model, picker, _) = await EditInFrenchAsync(_latest.ToString());

        Assert.Multiple(() =>
        {
            Assert.That(model.Title, Is.EqualTo("Hello"));
            Assert.That(picker!.Options.Single(o => o.Selected).Value, Is.EqualTo(_latest.ToString()));
        });
    }

    [Test]
    public async Task Edit_NewTranslation_Blank_EmptiesTheTextButNotTheSharedFields()
    {
        var (model, picker, _) = await EditInFrenchAsync(VariantStartingContentModel.BlankValue);

        Assert.Multiple(() =>
        {
            Assert.That(model.Title, Is.Empty);
            Assert.That(model.Code, Is.EqualTo("shared"));
            Assert.That(picker!.Options.Single(o => o.Selected).Value, Is.EqualTo(VariantStartingContentModel.BlankValue));
        });
    }

    [Test]
    public async Task Edit_NewTranslation_UnknownChoice_FallsBackToThePreferredVersion()
    {
        var (model, _, _) = await EditInFrenchAsync(Guid.NewGuid().ToString());

        Assert.That(model.Title, Is.EqualTo("v" + _published));
    }

    [Test]
    public async Task Edit_NewTranslation_NoHistory_StartsFromTheCurrentDraftWithOnlyBlank()
    {
        _handler.SupportsVersionHistory.Returns(false);

        var (model, picker, _) = await EditInFrenchAsync();

        Assert.Multiple(() =>
        {
            Assert.That(model.Title, Is.EqualTo("Hello"));
            Assert.That(picker!.Options.Select(o => o.Value), Is.EqualTo(new[] { VariantStartingContentModel.BlankValue }));
            Assert.That(picker.Options.Any(o => o.Selected), Is.False);
        });
    }

    [Test]
    public async Task Edit_InATranslation_LocksTheDefaultOwnedFieldsWithALinkToTheDefault()
    {
        var (_, _, view) = await EditInFrenchAsync();

        Assert.Multiple(() =>
        {
            Assert.That(view.ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey], Is.EqualTo(new[] { "Code" }));
            Assert.That(view.ViewData[FormFieldsTagHelper.LockedHelpHtmlViewDataKey] as string,
                Does.Contain("<a href=\"/wadmin/ct/edit/x\">Edit in the default language</a>"));
        });
    }

    [Test]
    public async Task Edit_InATranslationWithASegment_DefaultLanguageLinkDropsTheSegment()
    {
        _harness.Configure(_controller, ["Admin"]);
        _controller.Request.Path = "/wadmin/ct/edit/x";
        _controller.Request.QueryString = new QueryString("?culture=fr&segment=vip&from=blank");

        IActionResult result;
        using (_scope.Use(new ContentVariant("fr", "vip")))
            result = await _controller.Edit("ct", _nodeId, default);
        var view = (ViewResult)result;

        Assert.That(view.ViewData[FormFieldsTagHelper.LockedHelpHtmlViewDataKey] as string,
            Does.Contain("<a href=\"/wadmin/ct/edit/x\">Edit in the default language</a>"));
    }

    [Test]
    public async Task Edit_DefaultLanguage_LocksNothing()
    {
        _harness.Configure(_controller, ["Admin"]);

        var view = (ViewResult)await _controller.Edit("ct", _nodeId, default);

        Assert.Multiple(() =>
        {
            Assert.That(view.ViewData.ContainsKey(FormFieldsTagHelper.LockedPropertiesViewDataKey), Is.False);
            Assert.That(view.ViewData.ContainsKey("Variant:Creating"), Is.False);
        });
    }


    [Test]
    public async Task Publish_PostedCultureDifferentFromCookie_KeepsTheCultureQueryOnTheRedirect()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new SiteCultureInfo("en-us", true, 0), new SiteCultureInfo("fr-ca", false, 1)]);
        var controller = new AdminContentController(_registry, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(new WriteRegistryOver(_registry)),
            variantScope: _scope, siteContext: site, lifecycle: _gate);
        _harness.Configure(controller, ["Admin"]);
        controller.Url = new Microsoft.AspNetCore.Mvc.Routing.UrlHelper(controller.ControllerContext);
        controller.HttpContext.Request.ContentType = "application/x-www-form-urlencoded";
        controller.HttpContext.Request.Form = new FormCollection(new Dictionary<string, StringValues>
        {
            [WebWayCMS.Admin.Variants.ContentVariantScopeFilter.CultureKey] = "en-us",
        });
        controller.HttpContext.Request.Headers.Cookie = $"{AdminCultureSelection.CookieName}=fr-ca";
        _handler.SupportsPublishing.Returns(true);
        _handler.PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        var result = (LocalRedirectResult)await controller.Publish(
            "ct", _nodeId, "/wadmin/ct/edit/00000000-0000-0000-0000-000000000001?segment=seg", default);

        Assert.That(result.Url, Does.Contain("culture=en-us"));
    }

    [Test]
    public async Task Edit_NewTranslationOfAMissingItem_IsNotFound()
    {
        _harness.Configure(_controller, ["Admin"]);

        IActionResult result;
        using (_scope.Use(Fr))
            result = await _controller.Edit("ct", Guid.NewGuid(), default);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }
}
