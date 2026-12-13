using System.Reflection;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Attributes;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Services.Relations;

/// <summary>
/// The invariant relations a configuration type declares: each <c>[Invariant]</c> <c>[ContentRelation]</c> property
/// (inherited ones included) becomes an <see cref="InvariantRelation"/> of <c>config.{Property}</c> on the content
/// type that stores the configuration, so the store overlays the default variant's rows onto a translation when it
/// renders (for example a page's layout).
/// </summary>
public static class InvariantConfigRelations
{
    public static IReadOnlyList<InvariantRelation> Of(Type contentType, Type configurationType)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        ArgumentNullException.ThrowIfNull(configurationType);

        return configurationType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<InvariantAttribute>() != null
                     && p.GetCustomAttribute<ContentRelationAttribute>() != null)
            .Select(p => new InvariantRelation(contentType, ContentRelationRegistry.ConfigPrefix + p.Name))
            .ToList();
    }
}
