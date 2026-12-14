using Microsoft.AspNetCore.Http;

namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// Scoped, async-flow-local write variant. <see cref="Current"/> is the default variant until a scope opens (the
/// admin's variant switcher, MCP's culture/segment, the seeder), so existing writes are unchanged. A request may also
/// pin the whole request's write variant on its <see cref="ItemKey"/> (the draft preview's <c>?culture=</c>, where the
/// route transformer runs before the controller reads drafts); an explicit <see cref="Use"/> still wins.
/// </summary>
public sealed class ContentVariantScope : IContentVariantScope
{
    /// <summary>The <c>HttpContext.Items</c> key holding a request-wide write variant.</summary>
    public const string ItemKey = "WebWayCMS:ContentVariant";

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

    private void Close(ContentVariant? previous) => _ambient.Value = previous;

    private sealed class ScopeLease(ContentVariantScope owner, ContentVariant? previous) : IDisposable
    {
        public void Dispose() => owner.Close(previous);
    }
}
