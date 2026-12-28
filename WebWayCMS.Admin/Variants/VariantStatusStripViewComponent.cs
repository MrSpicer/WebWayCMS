using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// The per-item language status strip: one entry per enabled culture with its state for this item
/// ("English: Live · Français: Draft · Español: Not translated"), replacing the variant switcher's culture row.
/// Each entry posts the selected-culture change and stays on the item (the <c>AdminCulture</c> flow). Hidden on a
/// one-culture site, on a culture-neutral screen, in the picker modal, and for a node that is not an item.
/// <c>tabs</c> draws the entries as a row of tabs (the zone editor) instead of buttons.
/// </summary>
[ViewComponent(Name = "VariantStatusStrip")]
public sealed class VariantStatusStripViewComponent : ViewComponent
{
    private readonly ISiteContext _site;
    private readonly IContentVariantScope _scope;
    private readonly IAdminHandlerRegistry? _registry;

    public VariantStatusStripViewComponent(
        ISiteContext site, IContentVariantScope scope, IAdminHandlerRegistry? registry = null)
    {
        _site = site ?? throw new ArgumentNullException(nameof(site));
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        _registry = registry;
    }

    public async Task<IViewComponentResult> InvokeAsync(string? contentType, Guid? nodeId, bool tabs = false)
    {
        if (nodeId is not { } id || id == Guid.Empty || _registry == null)
            return Content(string.Empty);
        if (AdminModal.IsModalRequest(Request))
            return Content(string.Empty);

        var handler = _registry.GetHandler(contentType ?? string.Empty);
        if (handler == null || handler.IsCultureNeutral)
            return Content(string.Empty);

        var cultures = _site.Cultures;
        if (cultures.Count < 2)
            return Content(string.Empty);

        var variants = await handler.GetVariantsAsync(id, HttpContext.RequestAborted);
        var selected = AdminCultureSelection.CultureTagForVariant(_scope.Current, cultures);
        var items = cultures
            .Select(c =>
            {
                // The culture's variant: the default culture's is the bare default variant.
                var variantCulture = c.IsDefault ? string.Empty : c.Culture;
                var summary = variants.FirstOrDefault(v =>
                    v.Segment.Length == 0 && string.Equals(v.Culture, variantCulture, StringComparison.OrdinalIgnoreCase));
                return new VariantStatusItemModel
                {
                    Culture = c.Culture,
                    Label = AdminCultureSelection.DisplayName(c.Culture),
                    State = VariantItemStates.Of(summary, VariantItemStates.NotTranslated),
                    IsCurrent = string.Equals(c.Culture, selected, StringComparison.OrdinalIgnoreCase),
                };
            })
            .ToList();

        return View(tabs ? "Tabs" : null, new VariantStatusStripModel
        {
            Items = items,
            ReturnUrl = AdminCultureUrls.CultureSwitchReturnUrl(HttpContext),
        });
    }
}
