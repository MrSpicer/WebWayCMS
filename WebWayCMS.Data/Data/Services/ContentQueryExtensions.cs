using System.Linq.Expressions;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services;

/// <summary>
/// The single place version selection happens, replacing the hand-copied anti-joins. Both branches
/// are single-row index seeks against the filtered unique indexes on ContentVersion. The version-level
/// predicate (<see cref="VersionAt"/>) is the one definition: the content-type overload applies it to
/// <c>e.Version</c>.
/// </summary>
public static class ContentQueryExtensions
{
    public static IQueryable<T> AtReadContext<T>(this IQueryable<T> q, IContentReadContext ctx)
        where T : class, IVersionedContent
    {
        var version = VersionAt(ctx);
        var entity = Expression.Parameter(typeof(T), "e");
        var body = new ParameterReplacer(version.Parameters[0], Expression.Property(entity, nameof(IVersionedContent.Version)))
            .Visit(version.Body);
        return q.Where(Expression.Lambda<Func<T, bool>>(body, entity));
    }

    /// <summary>The versions a read in <paramref name="ctx"/> selects, for reads that are not typed by a content type.</summary>
    public static IQueryable<ContentVersion> AtReadContext(this IQueryable<ContentVersion> q, IContentReadContext ctx)
        => q.Where(VersionAt(ctx));

    /// <summary>
    /// The version a read context selects. A snapshot read pins the nodes it governs to the captured
    /// versions and reads everything else as published. A snapshot mode without a snapshot falls through to
    /// the published branch.
    /// </summary>
    private static Expression<Func<ContentVersion, bool>> VersionAt(IContentReadContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (ctx.Mode == ContentReadMode.Snapshot && ctx.Snapshot is { } snapshot)
        {
            var governed = snapshot.GovernedNodeIds;
            var versions = snapshot.VersionIds;
            return v => v.Culture == ctx.Culture
                     && v.Segment == ctx.Segment
                     && !v.Node.IsDeleted
                     && (governed.Contains(v.NodeId)
                            ? versions.Contains(v.Id)
                            : v.State == ContentVersionState.Published);
        }

        return v => v.Culture == ctx.Culture
                 && v.Segment == ctx.Segment
                 && !v.Node.IsDeleted
                 && (ctx.Mode == ContentReadMode.Draft
                        ? v.IsCurrentDraft
                        : v.State == ContentVersionState.Published);
    }

    /// <summary>Rewrites the version predicate's parameter to the content type's <c>Version</c> navigation.</summary>
    internal sealed class ParameterReplacer(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => node == from ? to : base.VisitParameter(node);
    }
}
