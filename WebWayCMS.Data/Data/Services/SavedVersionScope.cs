using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <summary>
/// The version numbers the writes of one async flow leave their items at, for a caller that must answer with the number of
/// its own save: read again afterwards, the item may already hold somebody else's.
/// </summary>
public sealed class SavedVersionScope : IDisposable
{
    private static readonly AsyncLocal<SavedVersionScope?> Ambient = new();

    private readonly Dictionary<(Guid NodeId, ContentVariant Variant), int> _numbers = [];
    private readonly SavedVersionScope? _outer = Ambient.Value;

    private SavedVersionScope()
    {
    }

    /// <summary>Collects what this async flow writes until it is disposed.</summary>
    public static SavedVersionScope Begin() => Ambient.Value = new SavedVersionScope();

    /// <summary>
    /// Tells the open scope, if any, that a write left <paramref name="variant"/> of the item at version
    /// <paramref name="number"/> (or found it there and had nothing to change).
    /// </summary>
    public static void Report(Guid nodeId, ContentVariant variant, int number)
    {
        if (Ambient.Value is { } scope)
            scope._numbers[(nodeId, variant)] = number;
    }

    /// <summary>
    /// Takes the rest of the calling async method out of the scope: what lifecycle handlers write is not the caller's save.
    /// </summary>
    internal static void Leave() => Ambient.Value = null;

    /// <summary>The number the last write left the item's variant at; null when none reported it.</summary>
    public int? NumberOf(Guid nodeId, ContentVariant variant)
        => _numbers.TryGetValue((nodeId, variant), out var number) ? number : null;

    public void Dispose() => Ambient.Value = _outer;
}
