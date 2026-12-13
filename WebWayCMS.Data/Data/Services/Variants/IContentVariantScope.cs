namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// The variant a write belongs to, ambient like <see cref="IChangeSetScope"/>: an admin request opens the variant
/// whose form it served and every store write in that flow stamps it. Default (no scope) is the default variant, so
/// a default-only site writes exactly as before.
/// </summary>
public interface IContentVariantScope
{
    /// <summary>The variant writes in the current async flow belong to.</summary>
    ContentVariant Current { get; }

    /// <summary>Makes <paramref name="variant"/> current until the returned handle is disposed (which restores the previous one).</summary>
    IDisposable Use(ContentVariant variant);
}
