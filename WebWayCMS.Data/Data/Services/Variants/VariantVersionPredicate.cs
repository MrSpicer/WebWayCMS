using System.Linq.Expressions;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// Builds the version predicate for a variant chain. A single-entry chain produces the plain one-variant predicate
/// (the same SQL as before variants). A longer chain selects the best-ranked matching version of each node and drops
/// the rest: a version is selected when a version of a better-ranked variant (one earlier in the chain) does not
/// exist in the same read state. The drop is an anti-join (<c>NOT EXISTS</c>) over the node's versions.
/// </summary>
internal static class VariantVersionPredicate
{
    private static readonly System.Reflection.MethodInfo AnyMethod = typeof(Enumerable)
        .GetMethods()
        .Single(m => m.Name == nameof(Enumerable.Any) && m.GetParameters().Length == 2);

    public static Expression<Func<ContentVersion, bool>> Build(ContentVariantChain chain, ContentReadMode mode)
    {
        var entries = chain.Entries;
        var version = Expression.Parameter(typeof(ContentVersion), "v");
        var state = State(version, mode);

        if (chain.IsSingleEntry)
        {
            var only = entries[0];
            var predicate = Expression.AndAlso(Match(version, [only]), state);
            return Expression.Lambda<Func<ContentVersion, bool>>(predicate, version);
        }

        Expression? selected = null;
        for (var rank = 0; rank < entries.Count; rank++)
        {
            var match = Match(version, [entries[rank]]);
            Expression term = match;
            if (rank > 0)
            {
                // A better-ranked variant already has a version of this node in the read state: this one is shadowed.
                var better = Expression.Parameter(typeof(ContentVersion), "w");
                var inner = Expression.AndAlso(State(better, mode),
                                               Match(better, entries.Take(rank).ToList()));
                term = Expression.AndAlso(match, Expression.Not(Any(version, better, inner)));
            }

            selected = selected == null ? term : Expression.OrElse(selected, term);
        }

        var body = Expression.AndAlso(state, selected!);
        return Expression.Lambda<Func<ContentVersion, bool>>(body, version);
    }

    /// <summary>The read-mode condition (a non-deleted node in the current draft or in the published state).</summary>
    private static Expression State(Expression version, ContentReadMode mode)
    {
        var node = Expression.Property(version, nameof(ContentVersion.Node));
        var deleted = Expression.Property(node, nameof(ContentNode.IsDeleted));
        var notDeleted = Expression.Not(deleted);
        var inState = mode == ContentReadMode.Draft
            ? (Expression)Expression.Property(version, nameof(ContentVersion.IsCurrentDraft))
            : Expression.Equal(
                Expression.Property(version, nameof(ContentVersion.State)),
                Expression.Constant(ContentVersionState.Published));
        return Expression.AndAlso(notDeleted, inState);
    }

    /// <summary>OR of <c>(Culture == c &amp;&amp; Segment == s)</c> for each entry.</summary>
    private static Expression Match(Expression version, IReadOnlyList<ContentVariant> entries)
    {
        Expression? match = null;
        foreach (var entry in entries)
        {
            var term = Expression.AndAlso(
                Expression.Equal(Expression.Property(version, nameof(ContentVersion.Culture)),
                                 Expression.Constant(entry.Culture)),
                Expression.Equal(Expression.Property(version, nameof(ContentVersion.Segment)),
                                 Expression.Constant(entry.Segment)));
            match = match == null ? term : Expression.OrElse(match, term);
        }

        return match!;
    }

    /// <summary><c>version.Node.Versions.Any(inner)</c>, i.e. the anti-join's EXISTS.</summary>
    private static Expression Any(Expression version, ParameterExpression item, Expression inner)
    {
        var versions = Expression.Property(
            Expression.Property(version, nameof(ContentVersion.Node)),
            nameof(ContentNode.Versions));
        return Expression.Call(AnyMethod.MakeGenericMethod(typeof(ContentVersion)), versions,
                               Expression.Lambda(inner, item));
    }

}
