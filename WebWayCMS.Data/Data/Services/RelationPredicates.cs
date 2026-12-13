using System.Linq.Expressions;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>EF-translatable predicates and keys over a versioned item's relation rows.</summary>
public static class RelationPredicates
{
    /// <summary>The item's version has relation <paramref name="name"/> to <paramref name="target"/>.</summary>
    public static Expression<Func<T, bool>> RelatesTo<T>(string name, Guid target) where T : class, IVersionedContent
        => e => e.Version.Relations.Any(r => r.Name == name && r.TargetNodeId == target);

    /// <summary>The item's version has relation <paramref name="name"/> to any of <paramref name="targets"/>.</summary>
    public static Expression<Func<T, bool>> RelatesToAny<T>(string name, IReadOnlyCollection<Guid> targets) where T : class, IVersionedContent
        => e => e.Version.Relations.Any(r => r.Name == name && targets.Contains(r.TargetNodeId));

    /// <summary>The item's version has no relation <paramref name="name"/>.</summary>
    public static Expression<Func<T, bool>> Lacks<T>(string name) where T : class, IVersionedContent
        => e => !e.Version.Relations.Any(r => r.Name == name);

    /// <summary>The ordinal of the item's relation <paramref name="name"/> to <paramref name="target"/>, for ordering.</summary>
    public static Expression<Func<T, int>> OrdinalOf<T>(string name, Guid target) where T : class, IVersionedContent
        => e => e.Version.Relations
                 .Where(r => r.Name == name && r.TargetNodeId == target)
                 .Select(r => r.Ordinal)
                 .FirstOrDefault();
}
