using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

using WebWayCMS.Admin.Partials;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// The admin variant switcher: one row of links per registered <see cref="IContentVariantAxis"/> (the free culture axis,
/// plus a paid module's segments). Each link reloads the current screen with the picked values as
/// <c>?culture=…</c>/<c>?segment=…</c>, keeping the rest of the query (a list filter, a return URL, a parent preselect).
/// Hidden when there is only one choice per axis (a default-only site), on a culture-neutral screen, and never inside
/// the picker modal. An axis whose current value is not the default is always shown, so a segment can always be left.
/// </summary>
[ViewComponent(Name = "VariantSwitcher")]
public sealed class VariantSwitcherViewComponent : ViewComponent
{
    private readonly IReadOnlyList<IContentVariantAxis> _axes;
    private readonly IContentVariantScope _scope;
    private readonly IAdminHandlerRegistry? _registry;

    public VariantSwitcherViewComponent(
        IEnumerable<IContentVariantAxis> axes, IContentVariantScope scope, IAdminHandlerRegistry? registry = null)
    {
        _axes = (axes ?? throw new ArgumentNullException(nameof(axes))).ToList();
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        _registry = registry;
    }

    /// <param name="segmentStates">
    /// The item's state per segment (<see cref="VariantItemStates.SegmentsAsync"/>): when given, the axes are drawn as
    /// pills, and each segment shows its state.
    /// </param>
    public IViewComponentResult Invoke(IReadOnlyDictionary<string, string>? segmentStates = null)
    {
        if (AdminModal.IsModalRequest(Request))
            return Content(string.Empty);

        if (AdminCultureNeutral.IsNeutralRequest(HttpContext, _registry))
            return Content(string.Empty);

        var current = CurrentValues(_scope.Current);
        var axes = _axes
            // The selected culture is the navbar dropdown now; the switcher keeps the module axes (segments).
            .Where(axis => !string.Equals(axis.Name, ContentVariantScopeFilter.CultureKey, StringComparison.OrdinalIgnoreCase))
            .Select(axis =>
            {
                var options = ContentVariantAxes.GetOptions(axis, _scope);
                var hasCurrent = !string.IsNullOrEmpty(current.GetValueOrDefault(axis.Name, string.Empty));
                return options.Count > 1 || hasCurrent
                    ? BuildAxis(axis, options, current, segmentStates)
                    : null;
            })
            .Where(axis => axis != null)
            .Cast<VariantAxisModel>()
            .ToList();
        if (axes.Count == 0)
            return Content(string.Empty);

        return View(segmentStates == null ? null : "Pills", new VariantSwitcherModel { Axes = axes });
    }

    private VariantAxisModel BuildAxis(
        IContentVariantAxis axis, IReadOnlyList<ContentVariantAxisOption> options, Dictionary<string, string> current,
        IReadOnlyDictionary<string, string>? segmentStates)
    {
        var states = axis.Name == "segment" ? segmentStates : null;
        var rendered = new List<VariantAxisOptionModel>();
        foreach (var option in options)
        {
            var values = new Dictionary<string, string>(current, StringComparer.OrdinalIgnoreCase)
            {
                [axis.Name] = option.Value,
            };
            rendered.Add(new VariantAxisOptionModel
            {
                Label = option.Label,
                Url = UrlFor(values),
                IsCurrent = string.Equals(option.Value, current.GetValueOrDefault(axis.Name, string.Empty), StringComparison.Ordinal),
                State = states?.GetValueOrDefault(option.Value, VariantItemStates.NoVersion),
            });
        }

        return new VariantAxisModel { Name = axis.Name, Label = axis.Label, Options = rendered };
    }

    /// <summary>The current value of each axis (the ambient write variant), defaulted to empty.</summary>
    private Dictionary<string, string> CurrentValues(ContentVariant variant)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var axis in _axes)
        {
            values[axis.Name] = axis.Name switch
            {
                "culture" => variant.Culture,
                "segment" => variant.Segment,
                _ => string.Empty,
            };
        }
        return values;
    }

    /// <summary>The current path plus every query value, the axis values replaced by <paramref name="values"/>.</summary>
    private string UrlFor(Dictionary<string, string> values)
    {
        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in Request.Query)
        {
            if (!values.ContainsKey(pair.Key) && !string.IsNullOrEmpty(pair.Value))
                query[pair.Key] = pair.Value.ToString();
        }
        foreach (var pair in values)
        {
            if (!string.IsNullOrEmpty(pair.Value))
                query[pair.Key] = pair.Value;
        }

        var path = (Request.PathBase + Request.Path).ToString();
        // Admin links stop carrying ?culture= (the selected-culture cookie names the language).
        var url = query.Count == 0 ? path : QueryHelpers.AddQueryString(path, query);
        return AdminVariantUrls.WithoutCulture(url);
    }
}
