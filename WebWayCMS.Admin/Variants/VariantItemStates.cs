using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Admin.Variants;

/// <summary>
/// An item's state in one variant, as the admin names it ("Live", "Draft", "Live · Draft", "Not translated"), and the
/// CSS class of the dot that shows it (<c>.variant-dot</c>). The names are resource keys: a view translates them.
/// </summary>
public static class VariantItemStates
{
    public const string Live = "Live";
    public const string LiveWithDraft = "Live · Draft";
    public const string Draft = "Draft";
    public const string NotTranslated = "Not translated";
    public const string NoVersion = "No version";

    /// <summary>The state of a variant; <paramref name="missing"/> when the item has no version in it.</summary>
    public static string Of(ContentVariantSummary? summary, string missing) => summary switch
    {
        null => missing,
        { IsPublished: true, HasDraft: true } => LiveWithDraft,
        { IsPublished: true } => Live,
        _ => Draft,
    };

    public static string DotClass(string state) => state switch
    {
        Live => "is-live",
        LiveWithDraft => "is-changed",
        Draft => "is-draft",
        _ => "is-missing",
    };

    /// <summary>
    /// The item's state per segment value (empty: the default segment) in the selected culture. A segment that is not in
    /// the result has no version. Empty for a type without a handler.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, string>> SegmentsAsync(
        IServiceProvider services, string contentType, Guid nodeId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var handler = services.GetService<IAdminHandlerRegistry>()?.GetHandler(contentType);
        if (handler == null)
            return new Dictionary<string, string>();

        var culture = services.GetService<IContentVariantScope>()?.Current.Culture ?? string.Empty;
        return (await handler.GetVariantsAsync(nodeId, ct))
            .Where(v => string.Equals(v.Culture, culture, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(v => v.Segment, v => Of(v, NoVersion), StringComparer.Ordinal);
    }
}
