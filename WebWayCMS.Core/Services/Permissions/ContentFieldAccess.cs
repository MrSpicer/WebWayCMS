using System.Reflection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// Asks View and Edit for each form field (<see cref="PermissionCatalogue.Fields"/>) or component setting
/// (<see cref="ComponentSettings"/>) in one batch, with the item's parents, creator and state, the way
/// <see cref="ContentFieldGuard"/> asks Edit when the form is saved.
/// </summary>
public sealed class ContentFieldAccess : IContentFieldAccess
{
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;
    private readonly IContentActorContext _actors;
    private readonly IContentVariantScope? _variants;
    private readonly IReadOnlyList<IContentComponentDescriber> _components;

    public ContentFieldAccess(
        IPermissionService permissions, IContentAncestry ancestry, IContentActorContext actors, IContentVariantScope? variants = null,
        IEnumerable<IContentComponentDescriber>? components = null)
    {
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
        _actors = actors ?? throw new ArgumentNullException(nameof(actors));
        _variants = variants;
        _components = components?.ToList() ?? [];
    }

    public async Task<ContentFormFieldAccess> ForFormAsync(string contentType, Guid? nodeId, Type formType, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(formType);
        if (_actors.Current.IsSystem)
            return ContentFormFieldAccess.Open;

        var fields = PermissionCatalogue.Fields(contentType, formType)
            .Select(f => f.Key![(contentType.Length + 1)..])
            .Select(name => (Field: name, Property: formType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!.Name))
            .ToList();
        return await AccessAsync(contentType, nodeId, null, null, fields, ct);
    }

    public Task<ContentFormFieldAccess> ForSettingsAsync(string contentType, Guid? nodeId, string componentKey, CancellationToken ct = default)
        => ForSettingsAsync(contentType, nodeId, null, componentKey, ct);

    public Task<ContentFormFieldAccess> ForNewItemSettingsAsync(
        string contentType, Guid parentNodeId, string componentKey, CancellationToken ct = default)
        => ForSettingsAsync(contentType, null, parentNodeId, componentKey, ct);

    private async Task<ContentFormFieldAccess> ForSettingsAsync(
        string contentType, Guid? nodeId, Guid? parentNodeId, string componentKey, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentException.ThrowIfNullOrWhiteSpace(componentKey);
        if (_actors.Current.IsSystem || Describer(contentType) is not { } describer
            || await describer.SettingsTypeAsync(componentKey, ct) is not { } settingsType)
            return ContentFormFieldAccess.Open;

        var settings = ComponentSettings.Of(componentKey, settingsType).Select(s => (s.Field, s.Property)).ToList();
        return await AccessAsync(contentType, nodeId, parentNodeId, (describer.Kind, componentKey), settings, ct);
    }

    public async Task HideSettingsAsync(string contentType, Guid? nodeId, object form, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(form);
        if (Describer(contentType) is not { } describer || await describer.DescribeAsync(form, ct) is not { } component
            || string.IsNullOrEmpty(component.Key))
            return;
        var access = await ForSettingsAsync(contentType, nodeId, component.Key, ct);
        if (access.Hidden.Count > 0)
            describer.TrySetSettings(form, ComponentSettings.Without(component.SettingsJson, access.Hidden));
    }

    public async Task<string> KeepHiddenSettingsAsync(
        string contentType, Guid nodeId, object stored, string componentKey, string? postedJson, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentException.ThrowIfNullOrWhiteSpace(componentKey);
        var posted = string.IsNullOrWhiteSpace(postedJson) ? "{}" : postedJson;
        if (Describer(contentType) is not { } describer || await describer.DescribeAsync(stored, ct) is not { } current
            || !string.Equals(current.Key, componentKey, StringComparison.OrdinalIgnoreCase))
            return posted;
        var access = await ForSettingsAsync(contentType, nodeId, componentKey, ct);
        return access.Hidden.Count == 0 ? posted : ComponentSettings.Keep(current.SettingsJson, posted, access.Hidden);
    }

    public async Task KeepHiddenSettingsAsync(string contentType, Guid nodeId, object stored, object form, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(form);
        if (Describer(contentType) is not { } describer || await describer.DescribeAsync(form, ct) is not { } posted
            || string.IsNullOrEmpty(posted.Key))
            return;
        var kept = await KeepHiddenSettingsAsync(contentType, nodeId, stored, posted.Key, posted.SettingsJson, ct);
        if (kept != posted.SettingsJson)
            describer.TrySetSettings(form, kept);
    }

    public async Task<IReadOnlySet<string>> UsableComponentsAsync(
        string contentType, Guid? parentNodeId, IReadOnlyCollection<string> keys, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(keys);
        var all = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (_actors.Current.IsSystem || keys.Count == 0 || Describer(contentType) is not { } describer)
            return all;

        List<Guid> ancestors = [];
        if (parentNodeId is { } parent)
        {
            ancestors.Add(parent);
            ancestors.AddRange(await _ancestry.AncestorsAsync(parent, ct));
        }
        return await AllowedComponentsAsync(ContentPermissions.Create, contentType, describer.Kind, ancestors, all, ct);
    }

    public async Task<IReadOnlySet<string>> KnownComponentsAsync(
        string contentType, IReadOnlyCollection<string> keys, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(keys);
        var all = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (_actors.Current.IsSystem || Describer(contentType) is not { } describer)
            return all;

        var known = await AllowedComponentsAsync(ContentPermissions.View, contentType, describer.Kind, [], all, ct);
        known.UnionWith(await AllowedComponentsAsync(ContentPermissions.Create, contentType, describer.Kind, [], all, ct));
        return known;
    }

    /// <summary>The components of <paramref name="keys"/> the actor holds <paramref name="permission"/> on, for an item of their own.</summary>
    private async Task<HashSet<string>> AllowedComponentsAsync(
        string permission, string contentType, PermissionTargetKind kind, IReadOnlyList<Guid> ancestors, IReadOnlyCollection<string> keys,
        CancellationToken ct)
    {
        var variant = _variants?.Current ?? ContentVariant.Default;
        var userId = PermissionSubject.From(_actors.Current.Principal).UserId;
        var ordered = keys.ToList();
        var decisions = await _permissions.CheckManyAsync(ordered.Select(key => new PermissionRequest(permission)
        {
            ContentType = contentType,
            ComponentKind = kind,
            ComponentKey = key,
            Ancestors = ancestors,
            Culture = variant.Culture,
            Segment = variant.Segment,
            CreatedBy = userId,
        }).ToList(), ct);
        return ordered.Where((_, i) => decisions[i].Allowed).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private IContentComponentDescriber? Describer(string contentType)
        => _components.FirstOrDefault(c => string.Equals(c.ContentType, contentType, StringComparison.OrdinalIgnoreCase));

    /// <summary>Hidden: may not view; read-only: may view but not edit. A component's settings are asked on the component.</summary>
    private async Task<ContentFormFieldAccess> AccessAsync(
        string contentType, Guid? nodeId, Guid? parentNodeId, (PermissionTargetKind Kind, string Key)? component,
        IReadOnlyList<(string Field, string Property)> fields, CancellationToken ct)
    {
        if (fields.Count == 0)
            return ContentFormFieldAccess.Open;

        var variant = _variants?.Current ?? ContentVariant.Default;
        var facts = nodeId is { } id ? await _ancestry.DescribeAsync(id, variant, ct) : ContentItemFacts.None;
        IReadOnlyList<Guid> ancestors = parentNodeId is { } parent ? [parent, .. await _ancestry.AncestorsAsync(parent, ct)] : facts.Ancestors;
        PermissionRequest Ask(string permission, string field) => new(permission)
        {
            ContentType = contentType,
            Field = field,
            ComponentKind = component?.Kind,
            ComponentKey = component?.Key,
            NodeId = nodeId,
            Ancestors = ancestors,
            Culture = variant.Culture,
            Segment = variant.Segment,
            State = facts.State,
            CreatedBy = nodeId == null ? PermissionSubject.From(_actors.Current.Principal).UserId : facts.CreatedBy,
        };
        var requests = fields.Select(f => Ask(ContentPermissions.View, f.Field))
            .Concat(fields.Select(f => Ask(ContentPermissions.Edit, f.Field)))
            .ToList();
        var decisions = await _permissions.CheckManyAsync(requests, ct);

        var hidden = fields.Where((_, i) => !decisions[i].Allowed).Select(f => f.Property).ToList();
        var readOnly = fields.Where((_, i) => decisions[i].Allowed && !decisions[fields.Count + i].Allowed).Select(f => f.Property).ToList();
        return new ContentFormFieldAccess(hidden, readOnly);
    }
}
