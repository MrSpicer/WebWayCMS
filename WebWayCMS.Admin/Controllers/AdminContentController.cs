using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Admin.Slots;
using WebWayCMS.Admin.Variants;
using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Redaction;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.Themes;
using WebWayCMS.Services.WidgetInheritance;
using WebWayCMS.TagHelpers;

namespace WebWayCMS.Controllers.Admin;

[RequirePermission(KernelPermissions.UseAdmin)]
[Route("wadmin")]
public class AdminContentController : Controller
{
    private static readonly Serilog.ILogger Logger = Serilog.Log.ForContext<AdminContentController>();

    /// <summary>The view a successful save inside the reference picker's modal renders.</summary>
    public const string RelationModalSavedViewPath = "~/Views/AdminShared/RelationModalSaved.cshtml";

    /// <summary>The flash when a Save and Publish saved the draft but the caller lacks the type's publish roles.</summary>
    public const string PublishDeniedMessage = "Saved as a draft; you are not allowed to publish this content.";

    /// <summary>The flash when a Save and Publish saved the draft of a type whose drafts are approved before they are published.</summary>
    public const string ApprovalPendingMessage = "Saved as a draft; it must be approved before it is published.";

    /// <summary>The flash when a Save and Submit saved the draft but the caller may not submit it.</summary>
    public const string SubmitDeniedMessage = "Saved as a draft; you are not allowed to submit this content for approval.";

    /// <summary>The flashes of the review actions that succeeded.</summary>
    public const string SubmittedMessage = "Submitted for approval.";
    public const string ApprovedMessage = "Approved.";
    public const string RejectedMessage = "Sent back to draft.";

    private readonly IAdminHandlerRegistry _registry;
    private readonly IWidgetRegistry _widgetRegistry;
    private readonly ContentRelationRegistry _relations;
    private readonly IContentTypeRegistrationService? _contentTypeRegistrations;
    private readonly IWidgetInheritOptionsProvider? _inheritOptions;
    private readonly IContentLifecycle? _lifecycle;
    private readonly IReadOnlyList<IAdminScreenObserver> _observers;
    private readonly IContentVariantScope? _variantScope;
    private readonly ISiteContext? _siteContext;
    private readonly IItemPermissions? _items;
    private readonly IPermissionService? _permissions;
    private readonly IContentFieldAccess? _fields;
    private readonly IContentZoneReader? _zones;
    private readonly IPageThemeResolver? _pageThemes;
    private readonly IUserAdminService? _users;
    private readonly IContentRedactionService? _redaction;

    /// <param name="observers">What modules learn from an editing screen opening; none (unit tests) shows no presence.</param>
    /// <param name="lifecycle">
    /// The content lifecycle gate whose guards decide every write action's 403; without one (unit tests) every write
    /// is refused, as the gate refuses one with no guard.
    /// </param>
    /// <param name="items">Decides who may view an item's form and history; none (unit tests) checks no item.</param>
    /// <param name="permissions">Decides who may view a type that is not content; none (unit tests) checks no type.</param>
    /// <param name="fields">Hides or locks the form fields the user may not view or edit; none (unit tests) shows them all.</param>
    public AdminContentController(
        IAdminHandlerRegistry registry,
        IWidgetRegistry widgetRegistry,
        ContentRelationRegistry relations,
        IContentTypeRegistrationService? contentTypeRegistrations = null,
        IWidgetInheritOptionsProvider? inheritOptions = null,
        IContentLifecycle? lifecycle = null,
        IEnumerable<IAdminScreenObserver>? observers = null,
        IContentVariantScope? variantScope = null,
        ISiteContext? siteContext = null,
        IItemPermissions? items = null,
        IPermissionService? permissions = null,
        IContentFieldAccess? fields = null,
        IContentZoneReader? zones = null,
        IPageThemeResolver? pageThemes = null,
        IUserAdminService? users = null,
        IContentRedactionService? redaction = null)
    {
        _users = users;
        _redaction = redaction;
        _items = items;
        _permissions = permissions;
        _fields = fields;
        _zones = zones;
        _pageThemes = pageThemes;
        _variantScope = variantScope;
        _siteContext = siteContext;
        _inheritOptions = inheritOptions;
        _lifecycle = lifecycle;
        _observers = observers?.ToList() ?? [];
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _widgetRegistry = widgetRegistry ?? throw new ArgumentNullException(nameof(widgetRegistry));
        _relations = relations ?? throw new ArgumentNullException(nameof(relations));
        _contentTypeRegistrations = contentTypeRegistrations;
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>Records the page's theme for pickers rendered by the result when the item is (or sits on) a page.</summary>
    private async Task SetPageThemeAsync(string contentType, Guid? itemId, Guid? zoneId, CancellationToken ct)
    {
        if (_pageThemes == null)
            return;
        Guid? pageId = null;
        if (string.Equals(contentType, "pages", StringComparison.OrdinalIgnoreCase))
            pageId = itemId;
        else if (StringComparer.OrdinalIgnoreCase.Equals(contentType, "contentzones")
                 && (zoneId ?? itemId) is { } contentZoneId && contentZoneId != Guid.Empty && _zones != null)
            pageId = await _zones.GetParentPageNodeForZoneAsync(contentZoneId, ct);
        else if (_zones != null)
        {
            if (zoneId is { } z && z != Guid.Empty)
                pageId = await _zones.GetParentPageNodeForZoneAsync(z, ct);
            else if (itemId is { } item && item != Guid.Empty)
                pageId = await _zones.GetParentPageNodeForItemAsync(item, ct);
        }
        if (pageId is { } id && id != Guid.Empty)
            PageThemeRequest.Set(HttpContext, await _pageThemes.ResolvePageThemeAsync(id, ct: ct));
    }

    /// <summary>Tells the modules that the editing screen opens; before it loads, so they miss no change made meanwhile.</summary>
    private async Task OpeningAsync(string contentType, Guid nodeId, EditorScreen screen, CancellationToken ct)
    {
        foreach (var observer in _observers)
            await observer.OpeningAsync(new AdminScreen(contentType, nodeId, screen), this, ct);
    }

    private IActionResult HandlerNotFound(string contentType) =>
        NotFound($"No admin handler registered for content type '{contentType}'.");

    /// <summary>
    /// The checks every action starts with: the content type's handler must exist (404) and support the action
    /// (<paramref name="supports"/>, else 404). Returns the refusal, or null with <paramref name="handler"/> set.
    /// A write action then asks <see cref="ForbidUnlessAllowedAsync"/>.
    /// </summary>
    private IActionResult? Guard(
        string contentType,
        out IAdminCrudHandler handler,
        Func<IAdminCrudHandler, bool>? supports = null)
    {
        handler = _registry.GetHandler(contentType)!;
        if (handler == null) return HandlerNotFound(contentType);
        if (supports != null && !supports(handler)) return NotFound();
        return null;
    }

    /// <summary>403 unless the lifecycle guards allow the request's user <paramref name="action"/> on the handler's type.</summary>
    private async Task<IActionResult?> ForbidUnlessAllowedAsync(
        IAdminCrudHandler handler, ContentLifecycleAction action, Guid? nodeId, CancellationToken ct)
        => await IsAllowedAsync(handler, action, nodeId, ct) ? null : Forbid();

    /// <summary>403 unless the guards allow the request's user to create an item of the handler's type in <paramref name="parentNodeId"/>.</summary>
    private async Task<IActionResult?> ForbidUnlessCreateAllowedAsync(
        IAdminCrudHandler handler, Guid? parentNodeId, string? componentKey, CancellationToken ct)
        => (await DecideAsync(new ContentOperation(
            ContentLifecycleAction.Save, handler.ContentType, ComponentKey: componentKey, ParentNodeId: parentNodeId), ct)).Allowed
            ? null
            : Forbid();

    private async Task<bool> IsAllowedAsync(IAdminCrudHandler handler, ContentLifecycleAction action, Guid? nodeId, CancellationToken ct)
        => (await DecideAsync(handler, action, nodeId, ct)).Allowed;

    /// <summary>Whether the user may do <paramref name="action"/>, and the guard's reason when not.</summary>
    private Task<(bool Allowed, string? Reason)> DecideAsync(
        IAdminCrudHandler handler, ContentLifecycleAction action, Guid? nodeId, CancellationToken ct)
        => DecideAsync(new ContentOperation(action, handler.ContentType, nodeId), ct);

    private async Task<(bool Allowed, string? Reason)> DecideAsync(ContentOperation operation, CancellationToken ct)
    {
        var decision = _lifecycle == null
            ? null
            : await _lifecycle.AuthorizeAsync(operation, ct);
        if (decision is not { Allowed: true })
            Logger.Warning("Denied admin write access to {Path}", Request.Path);
        return (decision?.Allowed == true, decision?.Reason);
    }

    /// <summary>
    /// The read checks. A type that is not content (CMS routes, form components) needs View on the type: 403. An item's
    /// form or history needs View on the item: 404, so an item the user may not see stays unknown. A content type's lists
    /// need neither: they show only what the user may view (<see cref="IContentPermissionFilters"/>).
    /// </summary>
    private async Task<IActionResult?> ReadGuardAsync(IAdminCrudHandler handler, Guid? nodeId, CancellationToken ct)
    {
        if (!handler.IsContentType)
            return _permissions == null
                   || (await _permissions.CheckAsync(new PermissionRequest(ContentPermissions.View) { ContentType = handler.ContentType }, ct)).Allowed
                ? null
                : Forbid();
        return nodeId is not { } id || _items == null || await _items.AllowsAsync(User, ContentPermissions.View, id, null, ct)
            ? null
            : NotFound();
    }

    /// <summary>
    /// The fields of <paramref name="vm"/> the user may not view (not rendered, so never sent) and may not edit (rendered
    /// locked, posting their stored values back unchanged).
    /// </summary>
    private async Task ApplyFieldAccessAsync(IAdminCrudHandler handler, Guid? id, object vm, CancellationToken ct)
    {
        if (_fields == null || !handler.IsContentType)
            return;
        var node = id is { } n && n != Guid.Empty ? n : (Guid?)null;
        var access = await _fields.ForFormAsync(handler.ContentType, node, vm.GetType(), ct);
        // The settings of the item's component (a page's page type) it may not view never reach the page either.
        await _fields.HideSettingsAsync(handler.ContentType, node, vm, ct);
        if (access.Hidden.Count > 0)
            ViewData[FormFieldsTagHelper.ExcludedPropertiesViewDataKey] = access.Hidden;
        if (access.ReadOnly.Count > 0)
            ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey] =
                (ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey] as IReadOnlyCollection<string> ?? []).Concat(access.ReadOnly).ToList();
    }

    /// <summary>
    /// Puts the stored values of the fields the user may not view back into a posted form: they were never sent, so the
    /// save keeps them instead of clearing them.
    /// </summary>
    private async Task KeepHiddenFieldsAsync(IAdminCrudHandler handler, Guid? id, object model, CancellationToken ct)
    {
        if (_fields == null || !handler.IsContentType || id is not { } nodeId || nodeId == Guid.Empty)
            return;
        var access = await _fields.ForFormAsync(handler.ContentType, nodeId, model.GetType(), ct);
        await CopyStoredAsync(handler, nodeId, model, access.Hidden, ct);
    }

    /// <summary>
    /// Shows the current values of the fields the user may not edit in the form of an old version: a locked field posts its
    /// value back, and the save refuses an old one as a change.
    /// </summary>
    private async Task KeepLockedFieldsAsync(IAdminCrudHandler handler, Guid nodeId, object model, CancellationToken ct)
    {
        if (_fields == null || !handler.IsContentType)
            return;
        var access = await _fields.ForFormAsync(handler.ContentType, nodeId, model.GetType(), ct);
        await CopyStoredAsync(handler, nodeId, model, access.ReadOnly, ct);
    }

    /// <summary>Copies the item's current values of <paramref name="names"/> into <paramref name="model"/>.</summary>
    private async Task CopyStoredAsync(
        IAdminCrudHandler handler, Guid nodeId, object model, IReadOnlyList<string> names, CancellationToken ct)
    {
        if (names.Count == 0 || await handler.GetUpsertViewModelAsync(nodeId, Request.Query, ct) is not { } stored
            || stored.GetType() != model.GetType())
            return;
        foreach (var name in names)
        {
            var property = model.GetType().GetProperty(name)!;
            if (property.CanWrite)
                property.SetValue(model, property.GetValue(stored));
        }
    }

    // ─── Top-level CRUD ───────────────────────────────────────────────────────

    [HttpGet("{contentType:admincontenttype}")]
    public async Task<IActionResult> Index(string contentType, CancellationToken ct)
    {
        if (Guard(contentType, out var handler) is { } denied) return denied;
        if (await ReadGuardAsync(handler, null, ct) is { } refused) return refused;

        var vm = await handler.GetIndexViewModelAsync(Request.Query, ct);
        return View(handler.IndexViewPath, vm);
    }

    [HttpGet("{contentType:admincontenttype}/create")]
    [ActionName("Create")]
    public async Task<IActionResult> Create(string contentType, CancellationToken ct)
    {
        if (Guard(contentType, out var handler) is { } denied) return denied;
        if (await ReadGuardAsync(handler, null, ct) is { } refused) return refused;
        var vm = await handler.GetUpsertViewModelAsync(null, Request.Query, ct) ?? handler.CreateEmptyUpsertViewModel();
        // A parent's "New {child}" link names the parent by its relation property (e.g. ?ArticleListId=…).
        RelationPreselect.Apply(vm, Request.Query);
        // The form is offered only to who may create there (the check its save makes, but for the component, which is not
        // chosen yet); without a gate (unit tests) it is shown, and the save refused.
        if (_lifecycle != null && await ForbidUnlessCreateAllowedAsync(handler, handler.CreateTargetOf(vm).ParentNodeId, null, ct) is { } forbidden)
            return forbidden;
        await ApplyFieldAccessAsync(handler, null, vm, ct);
        SetCreatingInVariantNotice(handler);
        if (AdminModal.IsModalRequest(Request))
            ViewData[AdminModal.ViewDataKey] = true;
        return View(handler.UpsertViewPath, vm);
    }

    [HttpGet("{contentType:admincontenttype}/edit/{id:guid}")]
    public async Task<IActionResult> Edit(string contentType, Guid id, CancellationToken ct)
    {
        if (Guard(contentType, out var handler) is { } denied) return denied;
        if (await ReadGuardAsync(handler, id, ct) is { } refused) return refused;

        var isModal = AdminModal.IsModalRequest(Request);
        // Before the form loads, so a change racing the load is reported rather than missed.
        if (!isModal)
            await OpeningAsync(handler.ContentType, id, EditorScreen.Form, ct);

        var variant = _variantScope?.Current ?? ContentVariant.Default;
        var vm = await handler.GetUpsertViewModelAsync(id, Request.Query, ct);
        if (vm == null && id != Guid.Empty && _variantScope != null && variant != ContentVariant.Default)
        {
            // The variant has no draft yet: the form starts from a default-language version (or a blank slate) the
            // admin picks. The first save starts the variant inside the store's save and applies the edits.
            vm = await StartingContentAsync(handler, _variantScope, id, ct);
            if (vm != null)
                ViewData["Variant:Creating"] = true;
        }

        if (vm == null) return NotFound();
        await LockDefaultOwnedFieldsAsync(handler, id, vm, ct);
        await ApplyFieldAccessAsync(handler, id, vm, ct);
        if (isModal)
            ViewData[AdminModal.ViewDataKey] = true;
        else
            ViewData[RelationChildrenPanelViewModel.ViewDataKey] = await RelationChildrenAsync(handler.ContentType, id, ct);
        await SetPageThemeAsync(contentType, id, null, ct);
        return View(handler.UpsertViewPath, vm);
    }

    /// <summary>
    /// On a create form in a non-default variant (a translation or a segment), the notice that the item is created
    /// in that variant only, with a link to the same form in the default language. Culture-neutral screens
    /// (registries, CMS routes, zones) never create into a variant, so they show no notice.
    /// </summary>
    private void SetCreatingInVariantNotice(IAdminCrudHandler handler)
    {
        if (AdminModal.IsModalRequest(Request) || handler.IsCultureNeutral)
            return;

        var variant = _variantScope?.Current ?? ContentVariant.Default;
        if (variant == ContentVariant.Default)
            return;

        var cultures = _siteContext?.Cultures ?? [];
        var defaultTag = cultures.FirstOrDefault(c => c.IsDefault)?.Culture;
        if (defaultTag == null)
            return;

        ViewData["Variant:CreatingNew"] = true;
        ViewData["Variant:CreatingNewCulture"] = variant.Culture;
        if (variant.Culture.Length > 0 && defaultTag.Length > 0)
        {
            ViewData["Variant:CreatingNewDefaultCulture"] = defaultTag;
            ViewData["Variant:CreatingNewDefaultUrl"] = AdminVariantUrls.WithCulture(
                $"{Request.PathBase}{Request.Path}{Request.QueryString}", defaultTag);
        }
    }

    /// <summary>
    /// The form of a translation that does not exist yet: the version the <c>?from=</c> query names (preselected: the
    /// latest published, else the current draft), or a blank slate, with the picker in ViewData. The starting content
    /// is the draft the row showed — the first variant of the write variant's fallback chain that has one
    /// (<c>fr-ca</c> → <c>fr</c> → default), so an item that exists only in an intermediate language opens with its
    /// text instead of a 404. Null when no variant of the chain has a current draft.
    /// </summary>
    private async Task<object?> StartingContentAsync(
        IAdminCrudHandler handler, IContentVariantScope scope, Guid id, CancellationToken ct)
    {
        object? current = null;
        VersionHistoryViewModel? history = null;
        var source = ContentVariant.Default;
        foreach (var fallback in ContentVariantFallback.After(scope.Current, _siteContext?.Cultures ?? []))
        {
            using (scope.Use(fallback))
            {
                current = await handler.GetUpsertViewModelAsync(id, Request.Query, ct);
                if (current == null)
                    continue;
                source = fallback;
                if (handler.SupportsVersionHistory)
                    history = await handler.GetVersionHistoryViewModelAsync(id, ct);
                break;
            }
        }
        if (current == null)
            return null;

        history?.RestrictToVariant(source);
        var versions = history?.Versions.Where(v => !v.IsDeleted).OrderByDescending(v => v.Version).ToList() ?? [];
        var latest = versions.FirstOrDefault(v => v.IsLatest);
        var preferred = versions.FirstOrDefault(v => v.IsPublished) ?? latest;

        var requested = Request.Query[VariantStartingContentModel.QueryKey].ToString();
        var selected = requested == VariantStartingContentModel.BlankValue
                       || versions.Any(v => v.Id.ToString() == requested)
            ? requested
            : preferred?.Id.ToString() ?? string.Empty;

        var vm = current;
        if (selected == VariantStartingContentModel.BlankValue)
        {
            VariantStartingContent.Blank(vm, await handler.GetDefaultOwnedFieldsAsync(id, vm.GetType(), ct) ?? []);
        }
        else if (Guid.TryParse(selected, out var versionId) && versionId != latest?.Id)
        {
            // An older version's values, saved against the source variant's current draft (the restore form's model).
            using (scope.Use(source))
                vm = await handler.GetRestoreVersionViewModelAsync(versionId, ct) ?? current;
        }

        var options = versions
            .Select(v => new VariantStartOption(
                v.Id.ToString(),
                $"Version {v.Version}{(v.IsPublished ? " · Published" : v.IsLatest ? " · Current draft" : string.Empty)}"
                    + (string.IsNullOrWhiteSpace(v.ChangeNote) ? string.Empty : $" · {v.ChangeNote}"),
                v.Id.ToString() == selected))
            .Append(new VariantStartOption(VariantStartingContentModel.BlankValue, "Blank (empty text fields)",
                selected == VariantStartingContentModel.BlankValue))
            .ToList();
        ViewData[VariantStartingContentModel.ViewDataKey] = new VariantStartingContentModel(options);
        // The save starts the translation: it is checked against the translation's own draft (none yet), never the
        // version it started from, so an edit of that one in another tab does not refuse it.
        if (vm is WebWayCMS.Models.BaseContentViewModel content)
            content.ExpectedVersionNumber = ContentVariant.NotStartedVersionNumber;
        return vm;
    }

    /// <summary>
    /// In a translation, the fields the default language owns render locked, each with a link to edit it there.
    /// </summary>
    private async Task LockDefaultOwnedFieldsAsync(IAdminCrudHandler handler, Guid? id, object vm, CancellationToken ct)
    {
        if (id is not { } nodeId || nodeId == Guid.Empty
            || (_variantScope?.Current ?? ContentVariant.Default) == ContentVariant.Default)
            return;

        var locked = await handler.GetDefaultOwnedFieldsAsync(nodeId, vm.GetType(), ct) ?? [];
        if (locked.Count == 0)
            return;

        // This form's own URL in the default language (a POST re-render posts to the same edit URL). The culture
        // query is the explicit switch (the link opens the default language; saving then keeps it if it differs
        // from the selected-culture cookie).
        var defaultUrl = AdminVariantUrls.WithoutVariant(
            $"{Request.PathBase}{Request.Path}{Request.QueryString}", VariantStartingContentModel.QueryKey);
        var defaultCulture = _siteContext?.Cultures.FirstOrDefault(c => c.IsDefault)?.Culture;
        if (!string.IsNullOrEmpty(defaultCulture))
            defaultUrl = AdminVariantUrls.WithCulture(defaultUrl, defaultCulture);
        ViewData[FormFieldsTagHelper.LockedPropertiesViewDataKey] = locked;
        // HTML in the admin's language (the resource's value is trusted markup; only the URL is a value).
        const string lockedHelp = "Shared by every language. <a href=\"{0}\">Edit in the default language</a>";
        ViewData[FormFieldsTagHelper.LockedHelpHtmlViewDataKey] = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            WebWayCMS.Forms.Localization.CmsTextLocalizer.Shared.FindName(lockedHelp) ?? lockedHelp,
            System.Text.Encodings.Web.HtmlEncoder.Default.Encode(defaultUrl));
    }

    /// <summary>
    /// One panel per containment that can place items under this content type (unless it opts out with
    /// <c>ShowInParentAdmin = false</c>), listing this item's children through it.
    /// </summary>
    private async Task<IReadOnlyList<RelationChildrenPanelViewModel>> RelationChildrenAsync(string contentType, Guid parentNodeId, CancellationToken ct)
    {
        var panels = new List<RelationChildrenPanelViewModel>();
        // The child types' admin-given names; without the registry the handlers' own names.
        var names = _contentTypeRegistrations == null
            ? new Dictionary<string, ContentTypeRegistrationDTO>()
            : await _contentTypeRegistrations.GetPublishedByKeyAsync(ct);
        foreach (var declaration in _relations.GetContainmentsTargeting(contentType).Where(d => d.Attribute.ShowInParentAdmin))
        {
            var child = _registry.GetHandler(declaration.SourceContentType);
            if (child == null)
                continue;

            panels.Add(new RelationChildrenPanelViewModel
            {
                ChildContentType = child.ContentType,
                ChildDisplayName = names.DisplayNameOr(child.ContentType, child.DisplayName),
                ChildPluralDisplayName = names.PluralDisplayNameOr(child.ContentType, ContentTypeDescriptor.Pluralize(child.DisplayName)),
                RelationName = declaration.Name,
                ParentNodeId = parentNodeId,
                Ordered = declaration.Attribute.Ordered,
                CanWrite = await ContentCreateAccess.AllowsAsync(_lifecycle, child.ContentType, ct, parentNodeId),
                Culture = _variantScope?.Current.Culture ?? string.Empty,
                Segment = _variantScope?.Current.Segment ?? string.Empty,
                // The chain read, so a child not translated into the selected variant shows its fallback, marked.
                Children = await child.GetRelatedChildrenInChainAsync(declaration.Name, parentNodeId, ct),
            });
        }
        return panels;
    }

    /// <summary>Reorders a parent's children through an ordered containment (the children panel's Up/Down).</summary>
    [HttpPost("{contentType:admincontenttype}/relations/{relationName}/{parentNodeId:guid}/reorder")]
    [ActionName("ReorderRelated")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReorderRelated(
        string contentType, string relationName, Guid parentNodeId, [FromBody] List<Guid> orderedIds, CancellationToken ct)
    {
        if (Guard(contentType, out var handler) is { } denied) return denied;
        if (await ForbidUnlessAllowedAsync(handler, ContentLifecycleAction.Reorder, parentNodeId, ct) is { } forbidden) return forbidden;

        var (success, errorMessage) = await handler.ReorderRelatedAsync(relationName, parentNodeId, orderedIds ?? [], ct);
        if (success)
            return Ok();

        // A child changed since the panel was rendered: a conflict the client can tell apart from a bad request.
        var error = new { error = errorMessage ?? "Failed to reorder the items." };
        return errorMessage == ContentStore<PageDTO>.StaleVersionMessage ? Conflict(error) : BadRequest(error);
    }

    [HttpPost("{contentType:admincontenttype}/edit/{id:guid?}")]
    [ActionName("Edit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPost(
        string contentType, Guid? id, CancellationToken ct, string? submitAction = null, string? returnUrl = null)
    {
        if (Guard(contentType, out var handler) is { } denied) return denied;
        var isCreate = id is null || id == Guid.Empty;
        if (!isCreate && await ForbidUnlessAllowedAsync(handler, ContentLifecycleAction.Save, id, ct) is { } forbidden) return forbidden;

        var model = handler.CreateEmptyUpsertViewModel();
        await TryUpdateModelAsync(model, model.GetType(), prefix: "");
        // A create is checked where the form puts the item, as its save is.
        if (isCreate)
        {
            var target = handler.CreateTargetOf(model);
            if (await ForbidUnlessCreateAllowedAsync(handler, target.ParentNodeId, target.ComponentKey, ct) is { } forbiddenCreate)
                return forbiddenCreate;
        }
        await KeepHiddenFieldsAsync(handler, id, model, ct);

        var isModal = AdminModal.IsModalRequest(Request);
        if (!ModelState.IsValid)
            return await ModalOrViewAsync(handler, model, id, isModal, ct);

        var result = await handler.SaveUpsertAsync(model, ct);
        if (!result.Success)
        {
            ModelState.AddModelError(
                result.ErrorField ?? string.Empty,
                result.ErrorMessage ?? "An error occurred.");
            return await ModalOrViewAsync(handler, model, id, isModal, ct);
        }

        // Publishing applies to the modal path too: the picker's Publish button must go live, not
        // strand the new item as a draft behind the early JSON return below. "Save and Publish" posts this for a
        // live item too. The publish is checked like the Publish action; a caller who may write but
        // not publish keeps the saved draft rather than losing the edit to a 403.
        // "Save and Submit": the saved draft goes up for approval; one who may not submit keeps the saved draft.
        if (string.Equals(submitAction, "submit", StringComparison.OrdinalIgnoreCase)
            && handler.SupportsPublishing
            && result.NodeId.HasValue)
        {
            if (!await IsAllowedAsync(handler, ContentLifecycleAction.Submit, result.NodeId, ct))
                TempData.FlashError(SubmitDeniedMessage);
            else if (await handler.ReviewAsync(result.NodeId.Value, ContentLifecycleAction.Submit, ct: ct) is { Success: false } submitted)
                TempData.FlashError(submitted.ErrorMessage);
            else
                TempData.FlashSuccess(SubmittedMessage);
        }

        if (string.Equals(submitAction, "publish", StringComparison.OrdinalIgnoreCase)
            && handler.SupportsPublishing
            && result.NodeId.HasValue)
        {
            var publish = await DecideAsync(handler, ContentLifecycleAction.Publish, result.NodeId, ct);
            if (!publish.Allowed)
            {
                TempData.FlashError(publish.Reason == PermissionLifecycleGuard.ApprovalRequiredMessage
                    ? ApprovalPendingMessage
                    : PublishDeniedMessage);
            }
            else
            {
                var publishResult = await handler.PublishAsync(result.NodeId.Value, ct);
                if (!publishResult.Success)
                    TempData.FlashError(publishResult.ErrorMessage);
                else if (!string.IsNullOrWhiteSpace(publishResult.ErrorMessage))
                    TempData.FlashSuccess(publishResult.ErrorMessage); // e.g. "Scheduled: goes live at …"
            }
        }

        if (isModal)
        {
            var title = new[] { "Title", "Pattern", "NavigationName", "Name" }
                .Select(name => model.GetType().GetProperty(name)?.GetValue(model) as string)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            // A page, not JSON: the modal form posts natively inside the iframe, and relation-modal.js reads the
            // saved item from this view and messages the source form's picker.
            ViewData[AdminModal.ViewDataKey] = true;
            return View(RelationModalSavedViewPath, new RelationModalSavedViewModel(result.NodeId, title ?? string.Empty));
        }

        return RedirectToLocalOrIndex(contentType, returnUrl);
    }

    /// <summary>
    /// A validation/save failure inside the picker modal re-renders the modal form with 422 (an ordinary
    /// page load in the iframe); outside it, the ordinary full-page form, which keeps showing who else edits the
    /// item and what changed since the form was first loaded (the cursor the form posted back).
    /// </summary>
    private async Task<IActionResult> ModalOrViewAsync(IAdminCrudHandler handler, object model, Guid? id, bool isModal, CancellationToken ct)
    {
        await LockDefaultOwnedFieldsAsync(handler, id, model, ct);
        await ApplyFieldAccessAsync(handler, id, model, ct);
        await SetPageThemeAsync(handler.ContentType, id, null, ct);
        if (!isModal)
        {
            if (id is { } nodeId && nodeId != Guid.Empty)
                await OpeningAsync(handler.ContentType, nodeId, EditorScreen.Form, ct);
            return View(handler.UpsertViewPath, model);
        }

        ViewData[AdminModal.ViewDataKey] = true;
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return View(handler.UpsertViewPath, model);
    }

    /// <summary>The flash when a delete removed only the selected language/segment version.</summary>
    public const string TranslationDeletedMessage = "Deleted the selected version; the item's other languages and versions are kept.";

    [HttpPost("{contentType:admincontenttype}/delete/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string contentType, Guid id, string? returnUrl, CancellationToken ct)
    {
        if (Guard(contentType, out var handler) is { } denied) return denied;

        // A zone item is removed in the selected variant (an inactive version), never deleted with its variant.
        var variant = _variantScope?.Current ?? ContentVariant.Default;
        if (variant != ContentVariant.Default && !handler.DeleteRemovesItem)
        {
            if (await ForbidUnlessAllowedAsync(handler, ContentLifecycleAction.DeleteVariant, id, ct) is { } forbidden) return forbidden;

            var deleted = await handler.DeleteVariantAsync(id, variant.Culture, variant.Segment, ct);
            if (!deleted.Success)
                TempData.FlashError(deleted.ErrorMessage ?? "The selected version could not be deleted.");
            else
                // A variant delete that removed the whole item (its last one) says so.
                TempData.FlashSuccess(string.IsNullOrEmpty(deleted.ErrorMessage)
                    ? TranslationDeletedMessage
                    : deleted.ErrorMessage);
            return RedirectToLocalOrIndex(contentType, returnUrl);
        }

        if (await ForbidUnlessAllowedAsync(handler, ContentLifecycleAction.Delete, id, ct) is { } forbiddenDelete) return forbiddenDelete;

        var result = await handler.TryDeleteAsync(id, ct);
        if (!result.Success)
            TempData.FlashError(result.ErrorMessage ?? "The item could not be deleted.");
        else if (result.DeletedDescendants > 0)
            TempData.FlashSuccess($"Deleted, together with the {result.DeletedDescendants} item(s) it contained.");
        return RedirectToLocalOrIndex(contentType, returnUrl);
    }

    // ─── Publishing ───────────────────────────────────────────────────────────

    [HttpPost("{contentType:admincontenttype}/publish/{nodeId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(string contentType, Guid nodeId, [FromForm] string? returnUrl, CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsPublishing) is { } denied) return denied;
        var publish = await DecideAsync(handler, ContentLifecycleAction.Publish, nodeId, ct);
        if (!publish.Allowed)
        {
            // A draft that still needs approval is no forbidden page: the user is told why.
            if (publish.Reason != PermissionLifecycleGuard.ApprovalRequiredMessage)
                return Forbid();
            TempData.FlashError(publish.Reason);
            return RedirectToLocalOrIndex(contentType, returnUrl);
        }

        var result = await handler.PublishAsync(nodeId, ct);
        if (!result.Success)
            TempData.FlashError(result.ErrorMessage);
        else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            TempData.FlashSuccess(result.ErrorMessage);

        return RedirectToLocalOrIndex(contentType, returnUrl);
    }

    /// <summary>
    /// Submits, approves or rejects the item's current draft (<paramref name="reviewAction"/>: submit, approve or reject); a
    /// rejection's <paramref name="reason"/> is kept in the draft's change note.
    /// </summary>
    [HttpPost("{contentType:admincontenttype}/review/{nodeId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(
        string contentType, Guid nodeId, [FromForm] string? reviewAction, [FromForm] string? reason, [FromForm] string? returnUrl,
        CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsPublishing) is { } denied) return denied;
        ContentLifecycleAction? action = reviewAction?.ToLowerInvariant() switch
        {
            "submit" => ContentLifecycleAction.Submit,
            "approve" => ContentLifecycleAction.Approve,
            "reject" => ContentLifecycleAction.Reject,
            _ => null,
        };
        if (action is not { } review) return BadRequest();
        if (await ForbidUnlessAllowedAsync(handler, review, nodeId, ct) is { } forbidden) return forbidden;

        var result = await handler.ReviewAsync(nodeId, review, reason, ct);
        if (!result.Success)
            TempData.FlashError(result.ErrorMessage);
        else
            TempData.FlashSuccess(review switch
            {
                ContentLifecycleAction.Submit => SubmittedMessage,
                ContentLifecycleAction.Approve => ApprovedMessage,
                _ => RejectedMessage,
            });

        return RedirectToLocalOrIndex(contentType, returnUrl);
    }

    [HttpPost("{contentType:admincontenttype}/unpublish/{nodeId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unpublish(string contentType, Guid nodeId, [FromForm] string? returnUrl, CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsPublishing) is { } denied) return denied;
        if (await ForbidUnlessAllowedAsync(handler, ContentLifecycleAction.Unpublish, nodeId, ct) is { } forbidden) return forbidden;

        var result = await handler.UnpublishAsync(nodeId, ct);
        if (!result.Success)
            TempData.FlashError(result.ErrorMessage);

        return RedirectToLocalOrIndex(contentType, returnUrl);
    }

    /// <summary>
    /// To <paramref name="returnUrl"/> when it is local (e.g. a zone's item list, or the parent whose
    /// children panel linked here), else to the content type's index. Never redirects off-site.
    /// </summary>
    private IActionResult RedirectToLocalOrIndex(string contentType, string? returnUrl)
    {
        var variant = _variantScope?.Current ?? ContentVariant.Default;
        var cultures = _siteContext?.Cultures ?? [];
        if (LocalReturnUrl(returnUrl) is { } local)
        {
            var target = AdminVariantUrls.WithVariant(local, variant);
            return LocalRedirect(AdminCultureUrls.WithCultureOverride(target, HttpContext, cultures));
        }

        return RedirectToAction(nameof(Index), new
        {
            contentType,
            culture = AdminCultureUrls.CultureOverride(HttpContext, cultures),
        });
    }

    /// <summary>
    /// Redirects to <c>/_preview/{nodeId}</c> for a type that supports preview. Sets no cookie: the route transformer
    /// marks that one request as a draft read, so drafts never leak site-wide, and checks that the user may view the
    /// page's draft.
    /// </summary>
    [HttpGet("{contentType:admincontenttype}/preview/{nodeId:guid}")]
    public async Task<IActionResult> Preview(
        string contentType, Guid nodeId, string? culture = null, string? segment = null, CancellationToken ct = default)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsPreview) is { } denied) return denied;

        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(culture))
            query.Add("culture=" + Uri.EscapeDataString(culture));
        if (!string.IsNullOrWhiteSpace(segment))
            query.Add("segment=" + Uri.EscapeDataString(segment));

        var suffix = query.Count > 0 ? "?" + string.Join("&", query) : string.Empty;
        return Redirect($"{PreviewConstants.PathPrefix}/{nodeId}{suffix}");
    }

    // ─── API list endpoints ────────────────────────────────────────────────────

    /// <summary>
    /// A picker's list. A containment picker on an existing item's form passes <paramref name="excludeSubtreeOf"/>
    /// (the item's node id), so the handler can leave out the item and its descendants.
    /// </summary>
    [HttpGet("{contentType:admincontenttype}/api/list")]
    public async Task<IActionResult> ApiList(string contentType, CancellationToken ct, [FromQuery] Guid? excludeSubtreeOf = null)
    {
        if (Guard(contentType, out var handler) is { } denied) return denied;
        if (await ReadGuardAsync(handler, null, ct) is { } refused) return refused;

        var items = excludeSubtreeOf is { } nodeId && nodeId != Guid.Empty
            ? await handler.GetApiListExcludingSubtreeAsync(nodeId, ct)
            : await handler.GetApiListAsync(ct);
        return Json(items);
    }

    [HttpGet("{contentType:admincontenttype}/api/{key}")]
    public async Task<IActionResult> SecondaryApiList(string contentType, string key, CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.HasSecondaryApiList) is { } denied) return denied;
        if (await ReadGuardAsync(handler, null, ct) is { } refused) return refused;

        var items = await handler.GetSecondaryApiListAsync(key, ct);
        return Json(items);
    }

    // ─── Registry endpoints ────────────────────────────────────────────────────

    [HttpGet("{contentType:admincontenttype}/registry")]
    public async Task<IActionResult> RegistryList(string contentType, CancellationToken ct = default)
    {
        if (Guard(contentType, out var handler, supports: h => h.RegistryHandler != null) is { } denied) return denied;
        return await handler.RegistryHandler!.GetAllAsync(ct);
    }

    [HttpGet("{contentType:admincontenttype}/registry/{name}/properties")]
    public async Task<IActionResult> RegistryProperties(
        string contentType, string name, Guid? itemId = null, Guid? zoneId = null, CancellationToken ct = default)
    {
        if (Guard(contentType, out var handler, supports: h => h.RegistryHandler != null) is { } denied) return denied;
        await SetPageThemeAsync(contentType, itemId, zoneId, ct);
        return await handler.RegistryHandler!.GetPropertiesAsync(name, ct);
    }

    [HttpPost("{contentType:admincontenttype}/registry/{name}/form")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistryForm(
        string contentType,
        string name,
        [FromBody] string? valuesJson,
        [FromQuery] string? displayMode = null,
        [FromQuery] Guid? itemId = null,
        [FromQuery] Guid? zoneId = null,
        CancellationToken ct = default)
    {
        if (Guard(contentType, out var handler, supports: h => h.RegistryHandler != null) is { } denied) return denied;
        await SetPageThemeAsync(contentType, itemId, zoneId, ct);

        // ?displayMode=single|list renders only that mode's configuration fields; anything else
        // (including no value) renders every field.
        WidgetDisplayMode? mode = Enum.TryParse<WidgetDisplayMode>(displayMode, ignoreCase: true, out var parsed)
            && (parsed == WidgetDisplayMode.Single || parsed == WidgetDisplayMode.List)
                ? parsed
                : null;

        // ?itemId= (editing an item) or ?zoneId= (adding to a zone) places the form in the zone tree: its relation
        // fields may then offer "inherit from parent" choices from what the item's ancestors render.
        IActionResult form;
        if (_inheritOptions != null && (itemId is { } i && i != Guid.Empty || zoneId is { } z && z != Guid.Empty))
        {
            var options = await _inheritOptions.GetOptionsAsync(name, itemId, zoneId, ct);
            // Adding (no item yet): a widget dropped into a parent's zone shows the parent's related content by
            // default, so its relation fields start in inherit mode.
            var adding = itemId is not { } existing || existing == Guid.Empty;
            form = await handler.RegistryHandler!.GetFormAsync(name, valuesJson, mode, options, inheritByDefault: adding, ct: ct);
        }
        else
            form = await handler.RegistryHandler!.GetFormAsync(name, valuesJson, mode, ct: ct);
        await ApplySettingsAccessAsync(handler.RegistryHandler!, name, itemId, zoneId, form, ct);
        return form;
    }

    /// <summary>
    /// A component's settings form (a widget's, a page type's) for the item <paramref name="itemId"/> (none: a new one, in the
    /// zone <paramref name="zoneId"/> when it names one): the
    /// settings the user may not view are left out, those they may not edit render locked.
    /// </summary>
    private async Task ApplySettingsAccessAsync(
        IAdminRegistryHandler registry, string name, Guid? itemId, Guid? zoneId, IActionResult form, CancellationToken ct)
    {
        if (_fields == null || form is not PartialViewResult { ViewData: { } viewData }
            || registry.ItemContentType is not { Length: > 0 } itemType)
            return;
        Guid? existing = itemId is { } id && id != Guid.Empty ? id : null;
        var access = existing == null && zoneId is { } zone && zone != Guid.Empty
            ? await _fields.ForNewItemSettingsAsync(itemType, zone, name, ct)
            : await _fields.ForSettingsAsync(itemType, existing, name, ct);
        if (access.Hidden.Count > 0)
            viewData[FormFieldsTagHelper.ExcludedPropertiesViewDataKey] = access.Hidden;
        if (access.ReadOnly.Count > 0)
            viewData[FormFieldsTagHelper.LockedPropertiesViewDataKey] = access.ReadOnly;
    }

    // ─── Widget metadata form ─────────────────────────────────────────────────

    /// <summary>
    /// Renders the per-item widget metadata form (the display mode plus the admin presentation
    /// fields) for the zone editor's settings (cog) dialog. The display-mode field is left out for
    /// widgets that do not support list mode.
    /// </summary>
    [HttpPost("widgets/registry/{name}/metadata-form")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> WidgetMetadataForm(string name, [FromBody] string? valuesJson, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return BadRequest(new { error = "Component name is required." });

        var component = await _widgetRegistry.GetByNameAsync(name, ct);
        if (component == null)
            return NotFound(new { error = $"Component '{name}' not found." });

        var metadata = WebWayCMS.Forms.DynamicConfigurationForm.Materialize(typeof(WidgetMetadata), valuesJson);
        var excluded = component.SupportsList ? null : new[] { nameof(WidgetMetadata.DisplayMode) };
        return WebWayCMS.Forms.DynamicConfigurationForm.Render(metadata, name, excludedProperties: excluded);
    }

    // ─── Version History (top-level) ──────────────────────────────────────────

    /// <summary>
    /// An item's version history. <paramref name="returnUrl"/> (local URLs only, e.g. the page zone editor
    /// that linked here) replaces the page's Back link and is carried through its restore/delete forms.
    /// </summary>
    [HttpGet("{contentType:admincontenttype}/versions/{nodeId:guid}")]
    [ActionName("VersionHistory")]
    public async Task<IActionResult> VersionHistory(string contentType, Guid nodeId, string? returnUrl, CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsVersionHistory) is { } denied) return denied;
        if (await ReadGuardAsync(handler, nodeId, ct) is { } refused) return refused;

        var vm = await handler.GetVersionHistoryViewModelAsync(nodeId, ct);
        if (vm == null) return NotFound();

        // The history is per variant: the selected one's versions only (the switcher on the page moves between them).
        var variant = _variantScope?.Current ?? ContentVariant.Default;
        vm.RestrictToVariant(variant);
        await FillAuthorNamesAsync(vm, ct);

        var local = LocalReturnUrl(returnUrl);
        if (local != null)
        {
            vm.ReturnUrl = AdminCultureUrls.WithCultureOverride(
                AdminVariantUrls.WithVariant(local, variant), HttpContext, _siteContext?.Cultures ?? []);
            vm.BackUrl = vm.ReturnUrl;
        }
        return View("~/Views/AdminShared/VersionHistory.cshtml", vm);
    }

    /// <summary>Replaces chosen personal data in every version of the item; the service logs the actor and item, never the text.</summary>
    [HttpPost("{contentType:admincontenttype}/redact/{nodeId:guid}")]
    [ActionName("Redact")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Redact(
        string contentType, Guid nodeId, string? searchText, string? replacement, string? returnUrl, CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsVersionHistory) is { } denied) return denied;
        if (await ReadGuardAsync(handler, nodeId, ct) is { } refused) return refused;
        if (_redaction == null) return NotFound();

        var result = await _redaction.RedactAsync(handler.ContentType, nodeId, searchText ?? string.Empty, replacement ?? "[redacted]", ct);
        if (result.Success)
            TempData.FlashSuccess(result.OccurrencesReplaced == 0
                ? "No matching text was found."
                : $"Redacted {result.OccurrencesReplaced} occurrence(s) in {result.VersionsChanged} version(s).");
        else
            TempData.FlashError(result.ErrorMessage ?? "The redaction failed.");
        return RedirectToVersionHistory(contentType, nodeId, returnUrl);
    }

    [HttpGet("{contentType:admincontenttype}/versions/{nodeId:guid}/edit/{id:guid}")]
    [ActionName("VersionRestoreEdit")]
    public async Task<IActionResult> VersionRestoreEdit(string contentType, Guid nodeId, Guid id, CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsVersionHistory) is { } denied) return denied;
        // The version's own item and state decide, whatever node the URL names.
        if (_items != null && !await _items.AllowsVersionAsync(User, ContentPermissions.View, id, ct)) return NotFound();

        var vm = await handler.GetRestoreVersionViewModelAsync(id, ct);
        if (vm == null) return NotFound();
        var item = _items == null ? nodeId : await _items.NodeOfVersionAsync(id, ct) ?? nodeId;
        await KeepLockedFieldsAsync(handler, item, vm, ct);
        await ApplyFieldAccessAsync(handler, item, vm, ct);
        await SetPageThemeAsync(contentType, nodeId, null, ct);
        return View(handler.UpsertViewPath, vm);
    }

    [HttpPost("{contentType:admincontenttype}/versions/{nodeId:guid}/restore/{id:guid}")]
    [ActionName("RestoreVersion")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreVersion(
        string contentType, Guid nodeId, Guid id, int? expectedVersionNumber, string? returnUrl, CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsVersionHistory) is { } denied) return denied;
        if (await ForbidUnlessAllowedAsync(handler, ContentLifecycleAction.Restore, nodeId, ct) is { } forbidden) return forbidden;

        var result = await handler.RestoreVersionAsync(id, expectedVersionNumber, ct);
        if (result.Success)
            TempData.FlashSuccess("Version restored as a draft.");
        else
            TempData.FlashError(result.ErrorMessage);

        return RedirectToVersionHistory(contentType, nodeId, returnUrl);
    }

    [HttpPost("{contentType:admincontenttype}/versions/{nodeId:guid}/delete/{id:guid}")]
    [ActionName("VersionDelete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VersionDelete(string contentType, Guid nodeId, Guid id, string? returnUrl, CancellationToken ct)
    {
        if (Guard(contentType, out var handler, supports: h => h.SupportsVersionHistory) is { } denied) return denied;
        if (await ForbidUnlessAllowedAsync(handler, ContentLifecycleAction.DeleteVersion, nodeId, ct) is { } forbidden) return forbidden;

        var (success, error) = await handler.TryDeleteVersionAsync(id, ct);
        if (!success)
            TempData.FlashError(error);

        return RedirectToVersionHistory(contentType, nodeId, returnUrl);
    }

    /// <summary>Back to the (variant-filtered) history of <paramref name="nodeId"/>, keeping the segment and any culture override.</summary>
    private async Task FillAuthorNamesAsync(VersionHistoryViewModel vm, CancellationToken ct)
    {
        if (_users == null)
            return;
        var ids = vm.Versions.Where(v => v.CreatedBy.HasValue)
            .Select(v => v.CreatedBy!.Value.ToString()).Distinct().ToList();
        if (ids.Count == 0)
            return;
        var names = await _users.GetDisplayNamesAsync(ids, ct);
        foreach (var version in vm.Versions.Where(v => v.CreatedBy.HasValue))
            version.AuthorName = names.GetValueOrDefault(version.CreatedBy!.Value.ToString());
    }

    private IActionResult RedirectToVersionHistory(string contentType, Guid nodeId, string? returnUrl)
    {
        var variant = _variantScope?.Current ?? ContentVariant.Default;
        return RedirectToAction(nameof(VersionHistory), new
        {
            contentType,
            nodeId,
            returnUrl = LocalReturnUrl(returnUrl),
            segment = variant.Segment.Length > 0 ? variant.Segment : null,
            culture = AdminCultureUrls.CultureOverride(HttpContext, _siteContext?.Cultures ?? []),
        });
    }

    /// <summary>The return URL when it is local to this site, else null (never an open redirect).</summary>
    private string? LocalReturnUrl(string? returnUrl) => Url.LocalOrDefault(returnUrl);
}
