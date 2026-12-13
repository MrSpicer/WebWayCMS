using System.Reflection;

using WebWayCMS.Data.Attributes;
using WebWayCMS.Data.Services.ContentTypes;

namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// Which members and relations of a content DTO are invariant (owned by the default variant), built once from the
/// content types registered in this host. Containment relations are always invariant (except the zone placement);
/// the relations listed here are the other ones, such as a page's layout. A non-default store read copies these members from the default variant's
/// version in the same read mode; a non-default save keeps them, so a translation can never change them.
/// </summary>
/// <remarks>
/// The marker lives on the DTO member, the one type both an admin and a rendering-only host can see: a
/// rendering-only host has no admin view models, but still overlays the default's values when it renders a
/// translation. The upsert view model marks the same property for the form; <c>InvariantDeclarationValidator</c>
/// refuses a view-model <c>[Invariant]</c> with no member of that name on its DTO.
/// </remarks>
public sealed class InvariantFieldMap
{
    /// <summary>A map with no invariant members (design time, unit tests, a host without content types).</summary>
    public static InvariantFieldMap Empty { get; } = new([]);

    private readonly Dictionary<Type, IReadOnlyList<PropertyInfo>> _members;
    private readonly Dictionary<Type, HashSet<string>> _relations;

    public InvariantFieldMap(IEnumerable<Type> contentTypes, IEnumerable<InvariantRelation>? relations = null)
    {
        ArgumentNullException.ThrowIfNull(contentTypes);

        _relations = new Dictionary<Type, HashSet<string>>();
        foreach (var relation in relations ?? [])
        {
            if (!_relations.TryGetValue(relation.ContentType, out var names))
                _relations[relation.ContentType] = names = new HashSet<string>(StringComparer.Ordinal);
            names.Add(relation.RelationName);
        }

        _members = new Dictionary<Type, IReadOnlyList<PropertyInfo>>();
        foreach (var type in contentTypes.Distinct())
        {
            var members = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetCustomAttribute<InvariantAttribute>() != null)
                .ToList();
            if (members.Count == 0)
                continue;

            foreach (var member in members)
            {
                if (!member.CanRead || !member.CanWrite)
                    throw new InvalidOperationException(
                        $"[Invariant] member '{type.Name}.{member.Name}' must have a public getter and setter.");
            }

            _members[type] = members;
        }
    }

    /// <summary>The map for every content type the host registered (both deployment modes).</summary>
    public static InvariantFieldMap FromRegistry(IContentTypeRegistry registry, IEnumerable<InvariantRelation>? relations = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return new InvariantFieldMap(registry.All.Select(d => d.ClrType), relations);
    }

    /// <summary>Whether <paramref name="dtoType"/>'s relation <paramref name="name"/> is owned by the default variant
    /// as a whole (a registered <see cref="InvariantRelation"/>; containment is decided per row by its kind).</summary>
    public bool IsInvariantRelation(Type dtoType, string name)
        => _relations.TryGetValue(dtoType, out var names) && names.Contains(name);

    /// <summary>The invariant members of <paramref name="dtoType"/> (empty when it has none).</summary>
    public IReadOnlyList<PropertyInfo> MembersOf(Type dtoType)
        => _members.GetValueOrDefault(dtoType) ?? [];

    /// <summary>Whether <paramref name="dtoType"/> keeps any member invariant.</summary>
    public bool HasInvariants(Type dtoType) => _members.ContainsKey(dtoType);

    /// <summary>Whether <paramref name="dtoType"/>'s member <paramref name="name"/> is invariant.</summary>
    public bool IsInvariant(Type dtoType, string name)
        => MembersOf(dtoType).Any(p => string.Equals(p.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// Copies <paramref name="dtoType"/>'s invariant member values from <paramref name="sourceDefault"/> to
    /// <paramref name="destinationVariant"/> (both DTOs of that type; used by the read overlay).
    /// </summary>
    public void CopyInvariants(Type dtoType, object sourceDefault, object destinationVariant)
    {
        ArgumentNullException.ThrowIfNull(sourceDefault);
        ArgumentNullException.ThrowIfNull(destinationVariant);

        foreach (var member in MembersOf(dtoType))
            member.SetValue(destinationVariant, member.GetValue(sourceDefault));
    }

    /// <summary>
    /// Copies the invariant member values from the default variant's DTO onto an upsert view model with members
    /// of the same name, so a save of another variant keeps what the default owns.
    /// </summary>
    public void CopyToView(object sourceDefault, object destinationView)
    {
        ArgumentNullException.ThrowIfNull(sourceDefault);
        ArgumentNullException.ThrowIfNull(destinationView);

        var viewType = destinationView.GetType();
        foreach (var member in MembersOf(sourceDefault.GetType()))
        {
            var property = viewType.GetProperty(member.Name, BindingFlags.Public | BindingFlags.Instance);
            if (property is { CanWrite: true })
                property.SetValue(destinationView, member.GetValue(sourceDefault));
        }
    }
}
