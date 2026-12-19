using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Startup;

/// <summary>
/// The admin read context. Serves drafts only when the user is authenticated as an Admin/Editor
/// <em>and</em> the request was marked as a draft read (<see cref="PreviewConstants.DraftRequestItemKey"/>) —
/// by the <c>/_preview</c> route resolution or an admin action; otherwise it serves published content.
/// A page-history preview (<see cref="PreviewConstants.SnapshotRequestItemKey"/>, Admin only) reads the
/// captured versions instead, and wins over a draft mark. The marks are per request, so previewing one
/// page never leaks drafts onto the live site. The variant chain is resolved lazily, after the transformer
/// has marked the request's culture.
/// </summary>
internal sealed class PreviewAwareReadContext : IContentReadContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IContentVariantResolver _resolver;
    private ContentVariantChain? _variants;
    private string? _memoCulture;
    private ContentVariant? _memoPinned;

    public PreviewAwareReadContext(IHttpContextAccessor httpContextAccessor, IContentVariantResolver? resolver = null)
    {
        _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
        _resolver = resolver ?? new DefaultContentVariantResolver();
    }

    public string Culture => Variants.Entries[0].Culture;

    public string Segment => Variants.Entries[0].Segment;

    /// <summary>
    /// The resolver's chain. A draft read on an admin screen pinned to a non-default write variant (the admin variant
    /// switcher, <see cref="ContentVariantScope.ItemKey"/>) starts with that variant, so the editor shows what that
    /// variant's visitors see: its own items first, then the fallbacks. A page-history snapshot read starts with its
    /// entry's pinned variant the same way, so a segment entry's captured items match the read. Memoized per inputs, since the transformer and
    /// the admin filter mark the request after the context may first be read; a read with no HttpContext (a cache
    /// factory off the request's flow) keeps the memoized chain.
    /// </summary>
    public ContentVariantChain Variants
    {
        get
        {
            var ctx = _httpContextAccessor.HttpContext;
            // A read running off the request's flow (a cache factory) has no HttpContext: it keeps the request's chain.
            if (ctx == null && _variants != null)
                return _variants;

            var culture = ctx?.Items[CmsRequestCulture.ItemKey] as string;
            var pinned = (IsDraftRequest() || ReadSnapshot() != null)
                         && ctx!.Items[ContentVariantScope.ItemKey] is ContentVariant v && v != ContentVariant.Default
                ? v
                : (ContentVariant?)null;
            if (_variants != null && _memoCulture == culture && _memoPinned == pinned)
                return _variants;

            var resolved = _resolver.Resolve();
            _memoCulture = culture;
            _memoPinned = pinned;
            return _variants = pinned is { } write && resolved.Entries[0] != write
                ? new ContentVariantChain([write, .. resolved.Entries])
                : resolved;
        }
    }

    public ContentReadMode Mode
        => ReadSnapshot() != null ? ContentReadMode.Snapshot
        : IsDraftRequest() ? ContentReadMode.Draft
        : ContentReadMode.Published;

    public ContentReadSnapshot? Snapshot => ReadSnapshot();

    private ContentReadSnapshot? ReadSnapshot()
    {
        var ctx = _httpContextAccessor.HttpContext;
        if (ctx?.User?.Identity?.IsAuthenticated != true || !ctx.User.IsInRole(PreviewConstants.AdminRole))
            return null;
        return ctx.Items.TryGetValue(PreviewConstants.SnapshotRequestItemKey, out var snapshot)
            ? snapshot as ContentReadSnapshot
            : null;
    }

    private bool IsDraftRequest()
    {
        var ctx = _httpContextAccessor.HttpContext;
        if (ctx?.User?.Identity?.IsAuthenticated != true)
            return false;
        if (!(ctx.User.IsInRole(PreviewConstants.AdminRole) || ctx.User.IsInRole(PreviewConstants.EditorRole)))
            return false;
        return ctx.Items.TryGetValue(PreviewConstants.DraftRequestItemKey, out var flag) && flag is true;
    }
}
