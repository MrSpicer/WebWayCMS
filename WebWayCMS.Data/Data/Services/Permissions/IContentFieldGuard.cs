namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Refuses a write that would change a field the actor may not edit (a field rule). Asked by the write handler on every
/// save and restore and by the page-history revert, so the admin, MCP and the history screens share it.
/// </summary>
public interface IContentFieldGuard
{
    /// <summary>
    /// The refusal naming the fields of <paramref name="contentType"/>'s form whose values differ between
    /// <paramref name="before"/> and <paramref name="after"/> and that the current actor may not edit on
    /// <paramref name="nodeId"/> (null for a new item); null when the write may go ahead. Each field is read from either
    /// object by name (a form, a DTO, or a DTO's version), so a form can be compared with a stored row. For a new item, the
    /// rules on the parents <paramref name="after"/>'s version is already placed in (a zone item's zone) and above count too.
    /// </summary>
    Task<string?> RefusalAsync(string contentType, Guid? nodeId, object? before, object after, CancellationToken ct = default);
}
