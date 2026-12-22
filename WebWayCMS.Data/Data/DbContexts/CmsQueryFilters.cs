using System.Linq.Expressions;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// The named query filters on <see cref="CmsDbContext"/>. Code that must see past one (a global uniqueness check,
/// boot maintenance) opts out by name: <c>IgnoreQueryFilters([CmsQueryFilters.Site])</c>.
/// </summary>
public static class CmsQueryFilters
{
    /// <summary>
    /// Scopes reads to the current site (<see cref="CmsDbContext.CurrentSiteId"/>): nodes, routes, recycle bin entries, versions (by their
    /// node) and every versioned content type (by its version's node), host types included. Off when the context has
    /// no site context (<see cref="CmsDbContext.SiteFilterEnabled"/>).
    /// </summary>
    public const string Site = "Site";

    /// <summary>The names of every filter, for <c>IgnoreQueryFilters</c>.</summary>
    public static readonly IReadOnlyCollection<string> SiteOnly = [Site];

    /// <summary>
    /// Adds the <see cref="Site"/> filter. Runs after every model contribution (host extensions included), so every
    /// <see cref="IVersionedContent"/> entity in the model gets it. The filter reads <paramref name="context"/>'s
    /// properties, which EF re-binds to the context running each query.
    /// </summary>
    internal static void ApplySite(ModelBuilder modelBuilder, CmsDbContext context)
    {
        var ctx = Expression.Constant(context);
        var enabled = Expression.Property(ctx, nameof(CmsDbContext.SiteFilterEnabled));
        var current = Expression.Property(ctx, nameof(CmsDbContext.CurrentSiteId));

        LambdaExpression Filter(Type entityType, Func<Expression, Expression> siteIdOf, bool tenantWide)
        {
            var e = Expression.Parameter(entityType, "e");
            var siteId = Expression.Convert(siteIdOf(e), typeof(Guid?));
            var matches = Expression.Equal(siteId, current);
            if (tenantWide)
                matches = Expression.OrElse(matches, Expression.Equal(siteId, Expression.Constant(null, typeof(Guid?))));
            return Expression.Lambda(Expression.OrElse(Expression.Not(enabled), matches), e);
        }

        static Expression NodeSite(Expression node) => Expression.Property(node, nameof(ContentNode.SiteId));
        static Expression VersionSite(Expression version) => NodeSite(Expression.Property(version, nameof(ContentVersion.Node)));

        modelBuilder.Entity<ContentNode>().HasQueryFilter(Site, Filter(typeof(ContentNode), NodeSite, tenantWide: true));
        modelBuilder.Entity<ContentVersion>().HasQueryFilter(Site, Filter(typeof(ContentVersion), VersionSite, tenantWide: true));
        modelBuilder.Entity<CMSRouteDTO>().HasQueryFilter(Site, Filter(typeof(CMSRouteDTO), e => Expression.Property(e, nameof(CMSRouteDTO.SiteId)), tenantWide: false));
        modelBuilder.Entity<RecycleBinEntryDTO>().HasQueryFilter(Site, Filter(typeof(RecycleBinEntryDTO), e => Expression.Property(e, nameof(RecycleBinEntryDTO.SiteId)), tenantWide: true));

        // A filter goes on a hierarchy's root only.
        var versioned = modelBuilder.Model.GetEntityTypes()
            .Where(t => t.BaseType == null && !t.IsOwned() && typeof(IVersionedContent).IsAssignableFrom(t.ClrType))
            .ToList();
        foreach (var entityType in versioned)
        {
            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(Site, Filter(entityType.ClrType,
                e => VersionSite(Expression.Property(e, nameof(IVersionedContent.Version))), tenantWide: true));
        }
    }
}
