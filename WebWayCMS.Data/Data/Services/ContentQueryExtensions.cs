using System.Linq.Expressions;
using System.Reflection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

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
        => q.WhereVersion(VersionAt(ctx));

    /// <summary>
    /// Each node's current draft in the best variant of <paramref name="chain"/> that has one (not deleted): what an
    /// admin editing the chain's first variant sees for an item that variant does not have yet.
    /// </summary>
    public static IQueryable<T> CurrentDraftsIn<T>(this IQueryable<T> q, ContentVariantChain chain)
        where T : class, IVersionedContent
        => q.WhereVersion(VariantVersionPredicate.Build(chain, ContentReadMode.Draft));

    /// <summary>
    /// Each node's published version in the best variant of <paramref name="chain"/> that has one (not deleted).
    /// </summary>
    public static IQueryable<T> PublishedIn<T>(this IQueryable<T> q, ContentVariantChain chain)
        where T : class, IVersionedContent
        => q.WhereVersion(VariantVersionPredicate.Build(chain, ContentReadMode.Published));

    private static IQueryable<T> WhereVersion<T>(this IQueryable<T> q, Expression<Func<ContentVersion, bool>> version)
        where T : class, IVersionedContent
    {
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
    /// versions and reads everything else as published along the request's variant chain: the entry captured only
    /// its own variant's items, so the layout, untranslated widgets and other content a translated page renders
    /// with appear exactly as its visitors see them (their fallback's published version). A snapshot mode without
    /// a snapshot falls through to the published branch.
    /// </summary>
    private static Expression<Func<ContentVersion, bool>> VersionAt(IContentReadContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (ctx.Mode == ContentReadMode.Snapshot && ctx.Snapshot is { } snapshot)
        {
            var governed = snapshot.GovernedNodeIds;
            var versions = snapshot.VersionIds;
            var published = VariantVersionPredicate.Build(ctx.Variants, ContentReadMode.Published);
            var v = Expression.Parameter(typeof(ContentVersion), "v");

            // governed.Contains(v.NodeId) ? versions.Contains(v.Id) && culture match : publishedInChain(v)
            var captured = Expression.AndAlso(
                Expression.Call(GuidsContains, Expression.Constant(governed), Expression.Property(v, nameof(ContentVersion.NodeId))),
                Expression.Call(GuidsContains, Expression.Constant(versions), Expression.Property(v, nameof(ContentVersion.Id))));
            var pinned = Expression.AndAlso(
                captured,
                Expression.AndAlso(
                    Expression.Equal(Expression.Property(v, nameof(ContentVersion.Culture)), Expression.Constant(ctx.Culture)),
                    Expression.Equal(Expression.Property(v, nameof(ContentVersion.Segment)), Expression.Constant(ctx.Segment))));
            var body = Expression.AndAlso(
                Expression.Not(Expression.Property(Expression.Property(v, nameof(ContentVersion.Node)), nameof(ContentNode.IsDeleted))),
                Expression.Condition(
                    Expression.Call(GuidsContains, Expression.Constant(governed), Expression.Property(v, nameof(ContentVersion.NodeId))),
                    pinned,
                    new ParameterReplacer(published.Parameters[0], v).Visit(published.Body)!));
            return Expression.Lambda<Func<ContentVersion, bool>>(body, v);
        }

        return VariantVersionPredicate.Build(ctx.Variants, ctx.Mode);
    }

    /// <summary><see cref="Enumerable.Contains{TSource}"/> over the snapshot's captured id arrays.</summary>
    private static readonly MethodInfo GuidsContains = typeof(Enumerable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2)
        .MakeGenericMethod(typeof(Guid));

    /// <summary>Rewrites the version predicate's parameter to the content type's <c>Version</c> navigation.</summary>
    internal sealed class ParameterReplacer(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => node == from ? to : base.VisitParameter(node);
    }
}
