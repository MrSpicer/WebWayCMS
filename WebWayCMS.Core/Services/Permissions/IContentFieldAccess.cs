namespace WebWayCMS.Services.Permissions;

/// <summary>
/// Which fields of a content type's form, and which settings of an item's component, the current actor may view and edit
/// (the field rules, else the item's).
/// </summary>
public interface IContentFieldAccess
{
    /// <summary>
    /// The access to the fields of <paramref name="formType"/>, the form of <paramref name="contentType"/>, on the item
    /// <paramref name="nodeId"/> (null for a new item) in the current variant; every field open for the system.
    /// </summary>
    Task<ContentFormFieldAccess> ForFormAsync(string contentType, Guid? nodeId, Type formType, CancellationToken ct = default);

    /// <summary>
    /// The access to the settings of the component <paramref name="componentKey"/> (a widget, a page type) of an item of
    /// <paramref name="contentType"/>, by property name; every setting open for the system, a type without components, or a
    /// component without settings.
    /// </summary>
    Task<ContentFormFieldAccess> ForSettingsAsync(string contentType, Guid? nodeId, string componentKey, CancellationToken ct = default);

    /// <summary>
    /// As <see cref="ForSettingsAsync"/>, for a new item put in <paramref name="parentNodeId"/> (a zone item's zone): the rules
    /// on that item and its parents count too.
    /// </summary>
    Task<ContentFormFieldAccess> ForNewItemSettingsAsync(
        string contentType, Guid parentNodeId, string componentKey, CancellationToken ct = default);

    /// <summary>Leaves the settings the actor may not view out of <paramref name="form"/>, a form of <paramref name="contentType"/>.</summary>
    Task HideSettingsAsync(string contentType, Guid? nodeId, object form, CancellationToken ct = default);

    /// <summary>
    /// <paramref name="postedJson"/>, the settings of <paramref name="componentKey"/> a user posted for the existing item
    /// <paramref name="nodeId"/>, with the settings they may not view as <paramref name="stored"/> (the item's stored row or form)
    /// holds them: they were never sent, so a save keeps them.
    /// </summary>
    Task<string> KeepHiddenSettingsAsync(
        string contentType, Guid nodeId, object stored, string componentKey, string? postedJson, CancellationToken ct = default);

    /// <summary>
    /// The same for a posted form of <paramref name="contentType"/>: its settings get the stored values of those the actor may
    /// not view.
    /// </summary>
    Task KeepHiddenSettingsAsync(string contentType, Guid nodeId, object stored, object form, CancellationToken ct = default);

    /// <summary>
    /// The components of <paramref name="keys"/> (widgets, page types) the actor may use for a new item of
    /// <paramref name="contentType"/> under <paramref name="parentNodeId"/> (its create on the component); all of them for the
    /// system or a type without components.
    /// </summary>
    Task<IReadOnlySet<string>> UsableComponentsAsync(
        string contentType, Guid? parentNodeId, IReadOnlyCollection<string> keys, CancellationToken ct = default);

    /// <summary>
    /// The components of <paramref name="keys"/> the actor may view or use on an item of <paramref name="contentType"/> of
    /// their own, whose description and settings a read may name; all of them for the system or a type without components.
    /// </summary>
    Task<IReadOnlySet<string>> KnownComponentsAsync(
        string contentType, IReadOnlyCollection<string> keys, CancellationToken ct = default);
}
