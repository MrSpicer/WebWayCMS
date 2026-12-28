using System.Reflection;

using WebWayCMS.Attributes;
using WebWayCMS.ContentDelivery.Models;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Forms;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.ContentDelivery;

/// <summary>
/// Reads the fields of a content type's form (<see cref="PermissionCatalogue.Fields"/>) from its published rows, and the settings
/// of a widget or page type, without those marked <see cref="NotDeliveredAttribute"/>. A field with no property of its name on the row is
/// not a stored value, so it is left out.
/// </summary>
internal sealed class DeliveredFieldReader
{
    private const string TitleField = "title";
    private const string SlugField = "slug";

    private readonly IContentWriteHandlerRegistry _handlers;
    private readonly AnonymousFieldAccess _access;

    public DeliveredFieldReader(IContentWriteHandlerRegistry handlers, AnonymousFieldAccess access)
    {
        _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
        _access = access ?? throw new ArgumentNullException(nameof(access));
    }

    /// <summary>The type and its fields; the title and slug every item has are not among them.</summary>
    public DeliveredType Describe(ContentTypeDescriptor type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new DeliveredType(
            type.Key,
            _handlers.GetHandler(type.Key)?.DisplayName ?? type.DisplayName ?? ContentTypeDescriptor.DeriveDisplayName(type.ClrType),
            Fields(type).Select(f => f.Field).ToList());
    }

    /// <summary>The published <paramref name="rows"/> as an anonymous visitor may see them.</summary>
    /// <param name="defaultCulture">The culture the default variant is in; empty when the site has one language.</param>
    public async Task<IReadOnlyList<DeliveredItem>> ReadAsync(
        ContentTypeDescriptor type, IReadOnlyList<IVersionedContent> rows, string defaultCulture, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(rows);
        var fields = Fields(type);
        var allows = await _access.ForAsync(type.Key, rows.Select(r => r.Version.NodeId).ToList(), ct);
        return rows.Select(row =>
        {
            var subject = PublishedSubject.Of(row);
            return new DeliveredItem(
                row.Version.NodeId,
                type.Key,
                allows(subject, TitleField) ? row.Version.Title : null,
                allows(subject, SlugField) ? row.Version.Slug : null,
                row.Version.Culture.Length > 0 ? row.Version.Culture : defaultCulture,
                row.Version.PublishedUtc,
                fields.Where(f => allows(subject, f.Field.Name)).ToDictionary(f => f.Field.Name, f => f.Read(row)));
        }).ToList();
    }

    /// <summary>The settings <paramref name="allows"/> lets a visitor view, by name; empty for a component without a settings type.</summary>
    public static IReadOnlyDictionary<string, object?> Settings(string componentKey, object? settings, Func<string, bool> allows)
    {
        ArgumentNullException.ThrowIfNull(allows);
        if (settings == null)
            return new Dictionary<string, object?>();
        var type = settings.GetType();
        return ComponentSettings.Of(componentKey, type)
            .Select(s => (s.Field, Property: type.GetProperty(s.Property)!))
            .Where(s => IsDelivered(s.Property) && allows(s.Field))
            .ToDictionary(s => s.Field, s => s.Property.GetValue(settings));
    }

    private List<(DeliveredField Field, Func<IVersionedContent, object?> Read)> Fields(ContentTypeDescriptor type)
    {
        var fields = new List<(DeliveredField, Func<IVersionedContent, object?>)>();
        if (_handlers.GetHandler(type.Key)?.CreateEmptyUpsertViewModel().GetType() is not { } form)
            return fields;

        var relations = RelationProperties.Describe(form).ToDictionary(r => r.Property.Name);
        foreach (var target in PermissionCatalogue.Fields(type.Key, form))
        {
            var name = target.Key![(type.Key.Length + 1)..];
            var property = Property(form, name)!;
            if (name is TitleField or SlugField || !IsDelivered(property))
                continue;
            if (relations.TryGetValue(property.Name, out var relation))
                fields.Add((new DeliveredField(name, target.DisplayName, relation.Attribute.TargetContentType, relation.IsMany), row => Targets(row, relation)));
            else if (Property(type.ClrType, name) is { } stored)
                fields.Add((new DeliveredField(name, target.DisplayName, null, false), stored.GetValue));
        }
        return fields;
    }

    private static object? Targets(IVersionedContent row, RelationPropertyInfo relation)
    {
        var targets = row.Version.EffectiveRelations()
            .Where(r => r.Name == relation.Name)
            .OrderBy(r => r.Ordinal)
            .Select(r => r.TargetNodeId)
            .ToList();
        return relation.IsMany ? targets : targets.Count > 0 ? targets[0] : null;
    }

    private static bool IsDelivered(PropertyInfo property) => property.GetCustomAttribute<NotDeliveredAttribute>() == null;

    private static PropertyInfo? Property(Type type, string name)
        => type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
}
