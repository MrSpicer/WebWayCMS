namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// Scoped, async-flow-local write variant. <see cref="Current"/> is the default variant until a scope opens (the
/// admin's variant switcher, MCP's culture/segment, the seeder), so existing writes are unchanged.
/// </summary>
public sealed class ContentVariantScope : IContentVariantScope
{
    private readonly AsyncLocal<ContentVariant?> _ambient = new();

    public ContentVariant Current => _ambient.Value ?? ContentVariant.Default;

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
