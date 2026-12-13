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

    /// <summary>
    /// The item has relation <paramref name="name"/> (to any of <paramref name="targets"/>, or to anything when
    /// <paramref name="targets"/> is null) by the variant rule: rows the default variant owns are read from the node's
    /// default version in <paramref name="mode"/> (Draft: its current draft; otherwise its published version), the rest
    /// from the item's own version. When the node has no default version (a variant-only node), its own rows stand.
    /// </summary>
    /// <param name="invariantName">
    /// True when every row of <paramref name="name"/> is owned by the default variant (an <c>[Invariant]</c> relation);
    /// false when only its containment rows are (containment is invariant, references and owned rows vary).
    /// </param>
    /// <remarks>Never use it for <see cref="ZoneRelations.Zone"/>: the zone placement varies per variant.</remarks>
    public static Expression<Func<T, bool>> HasVariantRelation<T>(
        string name, IReadOnlyCollection<Guid>? targets, ContentReadMode mode, bool invariantName)
        where T : class, IVersionedContent
    {
        var anyTarget = targets == null;
        var wanted = targets?.ToArray() ?? [];
        var draft = mode == ContentReadMode.Draft;
        return e =>
            (!invariantName
             && e.Version.Relations.Any(r => r.Name == name
                                          && (anyTarget || wanted.Contains(r.TargetNodeId))
                                          && r.Kind != RelationKind.Containment))
         || e.Version.Node.Versions.Any(v => (draft ? v.IsCurrentDraft : v.State == ContentVersionState.Published)
                                          && v.Culture == string.Empty
                                          && v.Segment == string.Empty
                                          && v.Relations.Any(r => r.Name == name
                                                               && (anyTarget || wanted.Contains(r.TargetNodeId))
                                                               && (invariantName || r.Kind == RelationKind.Containment)))
         || (!e.Version.Node.Versions.Any(v => (draft ? v.IsCurrentDraft : v.State == ContentVersionState.Published)
                                            && v.Culture == string.Empty
                                            && v.Segment == string.Empty)
             && e.Version.Relations.Any(r => r.Name == name
                                          && (anyTarget || wanted.Contains(r.TargetNodeId))
                                          && (invariantName || r.Kind == RelationKind.Containment)));
    }

    /// <summary>
    /// The ordinal of the item's relation <paramref name="name"/> to <paramref name="target"/> by the rule of
    /// <see cref="HasVariantRelation{T}"/>: the default version's owned row when there is one, else the item's own.
    /// </summary>
    public static Expression<Func<T, int>> VariantOrdinalOf<T>(
        string name, Guid target, ContentReadMode mode, bool invariantName) where T : class, IVersionedContent
    {
        var draft = mode == ContentReadMode.Draft;
        return e => e.Version.Node.Versions
                        .Where(v => (draft ? v.IsCurrentDraft : v.State == ContentVersionState.Published)
                                 && v.Culture == string.Empty
                                 && v.Segment == string.Empty)
                        .SelectMany(v => v.Relations)
                        .Where(r => r.Name == name && r.TargetNodeId == target
                                 && (invariantName || r.Kind == RelationKind.Containment))
                        .Select(r => (int?)r.Ordinal)
                        .FirstOrDefault()
                 ?? e.Version.Relations
                        .Where(r => r.Name == name && r.TargetNodeId == target)
                        .Select(r => (int?)r.Ordinal)
                        .FirstOrDefault()
                 ?? 0;
    }
}
