using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// Scoped, async-flow-local write variant. <see cref="Current"/> is the default variant until a scope opens (the
/// admin's selected culture, the variant switcher, MCP's culture/segment, the seeder), so existing writes are unchanged.
/// A request may also pin the whole request's write variant on its <see cref="ItemKey"/> (the draft preview's
/// <c>?culture=</c>, where the route transformer runs before the controller reads drafts); an explicit <see cref="Use"/>
/// still wins. A request-wide pin set by the route transformer is marked with <see cref="PinnedItemKey"/> so the admin
/// variant filter never overrules it, while a culture-cookie default may be overridden by a posted/query variant.
/// </summary>
public sealed class ContentVariantScope : IContentVariantScope
{
    /// <summary>The <c>HttpContext.Items</c> key holding a request-wide write variant.</summary>
    public const string ItemKey = "WebWayCMS:ContentVariant";

    /// <summary>The <c>HttpContext.Items</c> key marking a request-wide write variant pinned by the route transformer.</summary>
    public const string PinnedItemKey = "WebWayCMS:ContentVariantPinned";

    private readonly AsyncLocal<ContentVariant?> _ambient = new();
    private readonly IHttpContextAccessor? _http;

    public ContentVariantScope(IHttpContextAccessor? http = null)
    {
        _http = http;
    }

    public ContentVariant Current
    {
        get
        {
            if (_ambient.Value is { } ambient)
                return ambient;
            if (_http?.HttpContext?.Items[ItemKey] is ContentVariant requestWide)
                return requestWide;
            return ContentVariant.Default;
        }
    }

    public IDisposable Use(ContentVariant variant)
    {
        var previous = _ambient.Value;
        _ambient.Value = variant;
        return new ScopeLease(this, previous);
    }

    /// <summary>Pins <paramref name="variant"/> for the whole request (not overridable by the admin variant filter).</summary>
    public static void PinRequest(HttpContext httpContext, ContentVariant variant)
    {
        httpContext.Items[ItemKey] = variant;
        httpContext.Items[PinnedItemKey] = true;
    }

    /// <summary>True when <paramref name="httpContext"/> carries a request-wide variant pinned by the route transformer.</summary>
    public static bool IsPinned(HttpContext httpContext) => httpContext.Items.ContainsKey(PinnedItemKey);

    private void Close(ContentVariant? previous) => _ambient.Value = previous;

    private sealed class ScopeLease(ContentVariantScope owner, ContentVariant? previous) : IDisposable
    {
        public void Dispose() => owner.Close(previous);
    }
}
