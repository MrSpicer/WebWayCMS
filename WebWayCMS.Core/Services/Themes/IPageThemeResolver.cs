namespace WebWayCMS.Services.Themes;

/// <summary>Resolves the theme a page or page layout renders with (its site's public or admin theme).</summary>
public interface IPageThemeResolver
{
    Task<string?> ResolvePageThemeAsync(Guid? pageNodeId, bool isLayout = false, CancellationToken ct = default);
}
