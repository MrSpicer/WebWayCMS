using System.Reflection;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Services.Permissions;

/// <summary>
/// The field rules' check: the fields are the content type's form fields (<see cref="PermissionCatalogue.Fields"/>), its
/// form type taken from its write handler.
/// </summary>
public sealed class ContentFieldGuard : IContentFieldGuard
{
    private readonly IPermissionService _permissions;
    private readonly IContentAncestry _ancestry;
    private readonly IContentActorContext _actors;
    private readonly IServiceProvider _services;
    private readonly IContentVariantScope? _variants;

    /// <param name="services">The scope's provider: the handler registry is resolved when asked, since every handler depends on
    /// this guard.</param>
    public ContentFieldGuard(
        IPermissionService permissions, IContentAncestry ancestry, IContentActorContext actors, IServiceProvider services,
        IContentVariantScope? variants = null)
    {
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

        var changed = PermissionCatalogue.Fields(contentType, formType)
            .Select(f => (Field: f, Name: f.Key![(contentType.Length + 1)..]))
            .Where(f => !Equals(Value(before, f.Name), Value(after, f.Name)))
            .ToList();
        if (changed.Count == 0)
            return null;

        var variant = _variants?.Current ?? ContentVariant.Default;
        var facts = nodeId is { } id ? await _ancestry.DescribeAsync(id, variant, ct) : ContentItemFacts.None;
        var requests = changed.Select(f => new PermissionRequest(ContentPermissions.Edit)
        {
            ContentType = contentType,
            Field = f.Name,
            NodeId = nodeId,
            Ancestors = facts.Ancestors,
            Culture = variant.Culture,
            Segment = variant.Segment,
            State = facts.State,
            CreatedBy = nodeId == null ? PermissionSubject.From(_actors.Current.Principal).UserId : facts.CreatedBy,
        }).ToList();
        var decisions = await _permissions.CheckManyAsync(requests, ct);
        var refused = changed.Where((_, i) => !decisions[i].Allowed).Select(f => f.Field.DisplayName).ToList();
        return refused.Count == 0 ? null : RefusalMessage(refused);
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
