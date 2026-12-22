using System.Linq.Expressions;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Which items of a content type a user may use a permission on: the items an item rule decides
/// (<see cref="DecidedItems"/>, of which <see cref="AllowedItems"/> are allowed), and every other item by the state of its
/// version and its creator (<see cref="Grants"/>). Used as a database predicate, or for one item in memory.
/// </summary>
public sealed record ContentPermissionFilter(
    bool AllowsAll,
    IReadOnlyList<ContentPermissionGrant> Grants,
    Guid? UserId,
    IReadOnlyCollection<Guid> AllowedItems,
    IReadOnlyCollection<Guid> DecidedItems)
{
    /// <summary>No filter: the system, a system Admin, or a read outside a filtered scope.</summary>
    public static ContentPermissionFilter All { get; } = new(true, [], null, [], []);

    /// <summary>Whether the item <paramref name="nodeId"/>, its version in <paramref name="state"/>, created by <paramref name="createdBy"/>, is allowed.</summary>
    public bool Allows(Guid nodeId, ContentVersionState state, Guid? createdBy)
        => AllowsWithoutFacts(nodeId)
           ?? Grants.Any(g => g.State == state && (g.Own == null || g.Own == (createdBy != null && createdBy == UserId)));

    /// <summary>The answer for <paramref name="nodeId"/> when it does not depend on its state or creator; otherwise null.</summary>
    public bool? AllowsWithoutFacts(Guid nodeId)
    {
        if (AllowsAll || AllowedItems.Contains(nodeId))
            return true;
        if (DecidedItems.Contains(nodeId) || Grants.Count == 0)
            return false;
        var states = Enum.GetValues<ContentVersionState>();
        return Grants.Count == states.Length && Grants.All(g => g.Own == null) ? true : null;
    }

    /// <summary>The filter as a predicate on the rows of <typeparamref name="T"/>; null when it allows everything.</summary>
    public Expression<Func<T, bool>>? PredicateFor<T>() where T : IVersionedContent
    {
        if (VersionPredicate() is not { } predicate)
            return null;
        Expression<Func<T, ContentVersion>> version = e => e.Version;
        var body = new Replace(version.Body).Visit(predicate.Body);
        return Expression.Lambda<Func<T, bool>>(body, version.Parameters);
    }

    /// <summary>
    /// The versions of <paramref name="contentType"/> (its key, lower case) the filter allows, as a predicate on any
    /// version: one part of a query over several types.
    /// </summary>
    public Expression<Func<ContentVersion, bool>> OfType(string contentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        Expression<Func<ContentVersion, bool>> ofType = v => v.Node.ContentTypeKey.ToLower() == contentType;
        return VersionPredicate() is { } predicate ? And(ofType, predicate) : ofType;
    }

    /// <summary>The filter as a predicate on a version; null when it allows everything.</summary>
    public Expression<Func<ContentVersion, bool>>? VersionPredicate()
    {
        if (AllowsAll)
            return null;
        var grants = Grants.Select(Grant).Aggregate((Expression<Func<ContentVersion, bool>>)(v => false), Or);
        if (DecidedItems.Count == 0)
            return grants;
        var allowed = AllowedItems.ToList();
        var decided = DecidedItems.ToList();
        Expression<Func<ContentVersion, bool>> undecided = v => !decided.Contains(v.NodeId);
        return Or(v => allowed.Contains(v.NodeId), And(undecided, grants));
    }

    private Expression<Func<ContentVersion, bool>> Grant(ContentVersionState state, bool? own)
    {
        var user = UserId;
        return own switch
        {
            null => v => v.State == state,
            true => v => v.State == state && v.Node.CreatedBy == user,
            false => v => v.State == state && (v.Node.CreatedBy == null || v.Node.CreatedBy != user),
        };
    }

    private Expression<Func<ContentVersion, bool>> Grant(ContentPermissionGrant grant) => Grant(grant.State, grant.Own);

    /// <summary>Either predicate.</summary>
    public static Expression<Func<ContentVersion, bool>> Or(Expression<Func<ContentVersion, bool>> a, Expression<Func<ContentVersion, bool>> b)
        => Combine(a, b, Expression.OrElse);

    private static Expression<Func<ContentVersion, bool>> And(Expression<Func<ContentVersion, bool>> a, Expression<Func<ContentVersion, bool>> b)
        => Combine(a, b, Expression.AndAlso);

    private static Expression<Func<ContentVersion, bool>> Combine(
        Expression<Func<ContentVersion, bool>> a, Expression<Func<ContentVersion, bool>> b, Func<Expression, Expression, BinaryExpression> join)
        => Expression.Lambda<Func<ContentVersion, bool>>(
            join(a.Body, new Replace(a.Parameters[0]).Visit(b.Body)), a.Parameters);

    /// <summary>Puts one expression where the parameter was: each predicate here has exactly one.</summary>
    private sealed class Replace(Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => to;
    }
}
