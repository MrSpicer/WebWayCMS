using System.Reflection;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// The field rules' check: the fields are the content type's form fields (<see cref="PermissionCatalogue.Fields"/>), its
/// form type taken from its write handler, and the settings of the item's component (<see cref="IContentComponentDescriber"/>),
/// asked on the component (<c>{component}/{setting}</c>).
/// </summary>
public sealed class ContentFieldGuard : IContentFieldGuard
{
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;
    private readonly IContentActorContext _actors;
    private readonly IServiceProvider _services;
    private readonly IContentVariantScope? _variants;
    private readonly IReadOnlyList<IContentComponentDescriber> _components;

    /// <param name="services">The scope's provider: the handler registry is resolved when asked, since every handler depends on
    /// this guard.</param>
    public ContentFieldGuard(
        IPermissionService permissions, IContentAncestry ancestry, IContentActorContext actors, IServiceProvider services,
        IContentVariantScope? variants = null, IEnumerable<IContentComponentDescriber>? components = null)
    {
        _components = components?.ToList() ?? [];
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
        _actors = actors ?? throw new ArgumentNullException(nameof(actors));
        _variants = variants;
    }

    /// <summary>The refusal shown for fields the actor may not change ({0}: their names).</summary>
    public static string RefusalMessage(IEnumerable<string> fields) => $"You are not allowed to change {string.Join(", ", fields)}.";

    public async Task<string?> RefusalAsync(string contentType, Guid? nodeId, object? before, object after, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(after);
        if (_actors.Current.IsSystem
            || _services.GetService<IContentWriteHandlerRegistry>()?.GetHandler(contentType)?.CreateEmptyUpsertViewModel() is not { } form)
            return null;
        var formType = form.GetType();

        // (field, label, component): a form field has no component; a setting is asked on its component.
        var changed = PermissionCatalogue.Fields(contentType, formType)
            .Select(f => (Field: f.Key![(contentType.Length + 1)..], Label: f.DisplayName))
            .Where(f => !Equals(Value(before, f.Field), Value(after, f.Field)))
            .Select(f => (f.Field, f.Label, Component: ((PermissionTargetKind Kind, string Key)?)null))
            .ToList();
        changed.AddRange(await ChangedSettingsAsync(contentType, before, after, ct));
        if (changed.Count == 0)
            return null;

        var variant = _variants?.Current ?? ContentVariant.Default;
        var facts = nodeId is { } id ? await _ancestry.DescribeAsync(id, variant, ct) : ContentItemFacts.None;
        var ancestors = nodeId == null ? await NewItemAncestorsAsync(after, ct) : facts.Ancestors;
        var requests = changed.Select(f => new PermissionRequest(ContentPermissions.Edit)
        {
            ContentType = contentType,
            Field = f.Field,
            ComponentKind = f.Component?.Kind,
            ComponentKey = f.Component?.Key,
            NodeId = nodeId,
            Ancestors = ancestors,
            Culture = variant.Culture,
            Segment = variant.Segment,
            State = facts.State,
            CreatedBy = nodeId == null ? PermissionSubject.From(_actors.Current.Principal).UserId : facts.CreatedBy,
        }).ToList();
        var decisions = await _permissions.CheckManyAsync(requests, ct);
        var refused = changed.Where((_, i) => !decisions[i].Allowed).Select(f => f.Label).ToList();
        return refused.Count == 0 ? null : RefusalMessage(refused);
    }

    /// <summary>The parents a new item is placed in (its version, or its form), each followed by its own; none for an unplaced item.</summary>
    private async Task<IReadOnlyList<Guid>> NewItemAncestorsAsync(object item, CancellationToken ct)
    {
        var parents = item is IVersionedContent { Version: { } version }
            ? version.EffectiveRelations().Where(r => r.Kind == RelationKind.Containment).Select(r => r.TargetNodeId)
            : ContainmentParents.Of(item).Select(p => p.TargetNodeId);
        var ancestors = new List<Guid>();
        foreach (var parent in parents)
            ancestors.AddRange([parent, .. await _ancestry.AncestorsAsync(parent, ct)]);
        return ancestors;
    }

    /// <summary>
    /// The settings of the component <paramref name="after"/> has that differ from <paramref name="before"/>'s; against the
    /// component's defaults when <paramref name="before"/> is missing or has another component.
    /// </summary>
    private async Task<IEnumerable<(string Field, string Label, (PermissionTargetKind Kind, string Key)? Component)>> ChangedSettingsAsync(
        string contentType, object? before, object after, CancellationToken ct)
    {
        if (_components.FirstOrDefault(c => string.Equals(c.ContentType, contentType, StringComparison.OrdinalIgnoreCase)) is not { } describer
            || await describer.DescribeAsync(after, ct) is not { } component || string.IsNullOrEmpty(component.Key)
            || await describer.SettingsTypeAsync(component.Key, ct) is not { } settingsType)
            return [];
        var previous = before == null ? null : await describer.DescribeAsync(before, ct);
        var baseline = string.Equals(previous?.Key, component.Key, StringComparison.OrdinalIgnoreCase) ? previous!.SettingsJson : null;
        return ComponentSettings.Changed(component.Key, settingsType, baseline, component.SettingsJson)
            .Select(s => (s.Field, s.Label, ((PermissionTargetKind, string)?)(describer.Kind, component.Key)));
    }

    /// <summary>
    /// The member's value as JSON, so lists and nested values compare by content: the object's own, else its version's (a
    /// stored row keeps the title on its version); null when neither has it.
    /// </summary>
    private static string? Value(object? source, string name)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        if (source?.GetType().GetProperty(name, flags) is { CanRead: true } property)
            return JsonSerializer.Serialize(property.GetValue(source));
        return source is IVersionedContent { Version: { } version } && typeof(ContentVersion).GetProperty(name, flags) is { } shared
            ? JsonSerializer.Serialize(shared.GetValue(version))
            : null;
    }
}
