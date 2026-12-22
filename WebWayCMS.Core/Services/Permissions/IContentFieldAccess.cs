namespace WebWayCMS.Services.Permissions;

/// <summary>Which fields of a content type's form the current actor may view and edit (the field rules, else the item's).</summary>
public interface IContentFieldAccess
{
    /// <summary>
    /// The access to the fields of <paramref name="formType"/>, the form of <paramref name="contentType"/>, on the item
    /// <paramref name="nodeId"/> (null for a new item) in the current variant; every field open for the system.
    /// </summary>
    Task<ContentFormFieldAccess> ForFormAsync(string contentType, Guid? nodeId, Type formType, CancellationToken ct = default);
}
