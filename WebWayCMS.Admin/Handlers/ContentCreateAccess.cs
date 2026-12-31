using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>Whether the admin offers "New …" for a content type: the lifecycle guards allow its user to create one.</summary>
public static class ContentCreateAccess
{
    /// <summary>
    /// True when <paramref name="lifecycle"/> allows a create of <paramref name="contentType"/>, in
    /// <paramref name="parentNodeId"/> when it is known; false without a gate or a type.
    /// </summary>
    public static async Task<bool> AllowsAsync(
        IContentLifecycle? lifecycle, string? contentType, CancellationToken ct = default, Guid? parentNodeId = null)
        => lifecycle != null && !string.IsNullOrEmpty(contentType)
           && (await lifecycle.AuthorizeAsync(new ContentOperation(ContentLifecycleAction.Save, contentType, ParentNodeId: parentNodeId), ct)).Allowed;
}
