using System.Reflection;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// Asks View and Edit for each form field (<see cref="PermissionCatalogue.Fields"/>) in one batch, with the item's parents,
/// creator and state, the way <see cref="ContentFieldGuard"/> asks Edit when the form is saved.
/// </summary>
public sealed class ContentFieldAccess : IContentFieldAccess
{
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;
    private readonly IContentActorContext _actors;
    private readonly IContentVariantScope? _variants;

    public ContentFieldAccess(
        IPermissionService permissions, IContentAncestry ancestry, IContentActorContext actors, IContentVariantScope? variants = null)
    {
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _ancestry = ancestry ?? throw new ArgumentNullException(nameof(ancestry));
        _actors = actors ?? throw new ArgumentNullException(nameof(actors));
        _variants = variants;
    }

    public async Task<ContentFormFieldAccess> ForFormAsync(string contentType, Guid? nodeId, Type formType, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(formType);
        if (_actors.Current.IsSystem)
            return ContentFormFieldAccess.Open;

        var fields = PermissionCatalogue.Fields(contentType, formType)
            .Select(f => f.Key![(contentType.Length + 1)..])
            .Select(name => (Name: name, Property: formType.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!.Name))
            .ToList();
        if (fields.Count == 0)
            return ContentFormFieldAccess.Open;

        var variant = _variants?.Current ?? ContentVariant.Default;
        var facts = nodeId is { } id ? await _ancestry.DescribeAsync(id, variant, ct) : ContentItemFacts.None;
        PermissionRequest Ask(string permission, string field) => new(permission)
        {
            ContentType = contentType,
            Field = field,
            NodeId = nodeId,
            Ancestors = facts.Ancestors,
            Culture = variant.Culture,
            Segment = variant.Segment,
            State = facts.State,
            CreatedBy = nodeId == null ? PermissionSubject.From(_actors.Current.Principal).UserId : facts.CreatedBy,
        };
        var requests = fields.Select(f => Ask(ContentPermissions.View, f.Name))
            .Concat(fields.Select(f => Ask(ContentPermissions.Edit, f.Name)))
            .ToList();
        var decisions = await _permissions.CheckManyAsync(requests, ct);

        var hidden = fields.Where((_, i) => !decisions[i].Allowed).Select(f => f.Property).ToList();
        var readOnly = fields.Where((_, i) => decisions[i].Allowed && !decisions[fields.Count + i].Allowed).Select(f => f.Property).ToList();
        return new ContentFormFieldAccess(hidden, readOnly);
    }
}
