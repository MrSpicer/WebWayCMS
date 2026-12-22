namespace WebWayCMS.Data.Models;

/// <summary>
/// Content whose component is a permission target of its own: a page's page type, a zone item's widget. Viewing it on the
/// public site also needs <c>content.view</c> on the component. Implemented explicitly, so EF and the cache's JSON never
/// see it.
/// </summary>
public interface IComponentContent
{
    /// <summary>The component's target kind (<see cref="PermissionTargetKind.PageType"/> or <see cref="PermissionTargetKind.Widget"/>).</summary>
    PermissionTargetKind ComponentKind { get; }

    /// <summary>The component's key: the page controller or widget name.</summary>
    string ComponentKey { get; }
}
