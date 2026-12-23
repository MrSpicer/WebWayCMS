using System.Linq.Expressions;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <summary>
/// Manages CMS routes. Routes are plain rows (no version history) — they are written by Publish and
/// hard-deleted/replaced, never by Save.
/// </summary>
public sealed class CMSRouteService : ICMSRouteService
{
    private readonly CmsDbContext _context;
    private readonly ICMSRouteRegistry _registry;
    private readonly IAdminRouteReservations _adminReservations;
    private readonly IContentReadContext? _readContext;
    private readonly IContentVariantScope? _variantScope;
    private readonly ISiteRegistry? _siteRegistry;

    public CMSRouteService(
        CmsDbContext context,
        ICMSRouteRegistry registry,
        IAdminRouteReservations? adminReservations = null,
        IContentReadContext? readContext = null,
        IContentVariantScope? variantScope = null,
        ISiteRegistry? siteRegistry = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _adminReservations = adminReservations ?? new NoAdminRouteReservations();
        _readContext = readContext;
        _variantScope = variantScope;
        _siteRegistry = siteRegistry;
    }

    /// <summary>The cultures a read matches, best first (the current read chain), the default culture last.</summary>
    private IReadOnlyList<string> ReadCultures()
    {
        if (_readContext == null)
            return [SiteCultures.DefaultCulture];

        var cultures = new List<string>();
        foreach (var entry in _readContext.Variants.Entries)
        {
            if (!cultures.Contains(entry.Culture))
                cultures.Add(entry.Culture);
        }
        // A chain always ends with the default variant, so this is never empty.
        return cultures;
    }

    /// <summary>The culture a write belongs to (the ambient variant scope), the default culture when none is open.</summary>
    private string WriteCulture()
        => SiteCultures.Normalize(_variantScope?.Current.Culture) ?? SiteCultures.DefaultCulture;

    public async Task<CMSRouteMatchResult?> MatchRouteAsync(string path, CancellationToken ct = default)
    {
        path = RoutePatternRules.Normalize(path);

        var activeRoutes = await _registry.GetActiveRoutesAsync(ct);

        // Match the whole culture chain in one pass: the most specific (literal) pattern wins over a parameterized
        // one in any culture, then the best-ranked culture (the requested one, then its fallbacks), then the explicit
        // Order. A row whose culture is off this request's chain can never serve it.
        var cultures = ReadCultures();
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < cultures.Count; i++)
            rank.TryAdd(cultures[i], i);

        var ordered = activeRoutes
            .Where(r => !r.IsReserved && rank.ContainsKey(r.Culture))
            .OrderBy(r => r.Pattern.Contains('{') ? 1 : 0)
            .ThenBy(r => rank[r.Culture])
            .ThenBy(r => r.Order)
            .ThenBy(r => r.Pattern.Length);

        foreach (var route in ordered)
        {
            var match = TryMatchPattern(route.Pattern, path);
            if (match != null)
            {
                return new CMSRouteMatchResult
                {
                    Route = route,
                    RouteValues = match
                };
            }
        }

        return null;
    }

    // Every row is active (a route is removed, never deactivated), so both reads are the whole table in match order.
    public Task<List<CMSRouteDTO>> GetActiveRoutesAsync(CancellationToken ct = default)
        => GetAllRoutesAsync(ct);

    public async Task<List<CMSRouteDTO>> GetAllRoutesAsync(CancellationToken ct = default)
    {
        return await _context.Set<CMSRouteDTO>()
            .AsNoTracking()
            .OrderBy(r => r.Order)
            .ThenBy(r => r.Pattern.Length)
            .ToListAsync(ct);
    }

    public async Task<List<CMSRouteDTO>> GetByOwningContentAsync(Guid owningContentNodeId, CancellationToken ct = default)
    {
        return await _context.Set<CMSRouteDTO>()
            .AsNoTracking()
            .Where(r => r.OwningContentNodeId == owningContentNodeId)
            .ToListAsync(ct);
    }

    public async Task<CMSRouteDTO?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.Set<CMSRouteDTO>()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public async Task<bool> IsPatternAvailableAsync(
        string pattern, Guid? excludeNodeId = null, Guid? excludeRouteId = null, CancellationToken ct = default,
        Guid? excludeRouteNodeId = null)
    {
        pattern = RoutePatternRules.Normalize(pattern);

        var culture = WriteCulture();
        return !await HasPatternConflictAsync(pattern, culture, _context.CurrentSiteId, row =>
            (excludeRouteId.HasValue && row.Id == excludeRouteId.Value)
            || (excludeNodeId.HasValue && row.OwningContentNodeId == excludeNodeId.Value)
            || (excludeRouteNodeId.HasValue && row.RouteNodeId == excludeRouteNodeId.Value), ct);
    }

    private sealed record PatternRow(Guid Id, string Culture, Guid? OwningContentNodeId, Guid? RouteNodeId);

    /// <summary>
    /// Whether another route holds <paramref name="pattern"/> in a culture whose URL space overlaps
    /// <paramref name="culture"/>: the same culture, or a culture that is or falls back to (or has as a fallback) the
    /// other. A row in a more specific culture shadows a fallback row at the same pattern, and a fallback row cannot
    /// be added behind a more specific one either. Only <paramref name="siteId"/>'s routes count: each site has its
    /// own paths (null, a context with no site, compares with every route).
    /// </summary>
    private async Task<bool> HasPatternConflictAsync(
        string pattern, string culture, Guid? siteId, Func<PatternRow, bool> isSame, CancellationToken ct)
    {
        var rows = await _context.Set<CMSRouteDTO>()
            .IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
            .AsNoTracking()
            .Where(r => r.Pattern == pattern && (siteId == null || r.SiteId == siteId))
            .Select(r => new PatternRow(r.Id, r.Culture, r.OwningContentNodeId, r.RouteNodeId))
            .ToListAsync(ct);

        var siteCultures = _siteRegistry?.CulturesOf(siteId) ?? [];
        return rows.Any(row => !isSame(row) && CulturesOverlap(culture, row.Culture, siteCultures));
    }

    private static bool CulturesOverlap(string first, string second, IReadOnlyList<SiteCultureInfo> siteCultures)
        => string.Equals(first, second, StringComparison.Ordinal)
           || FallbackChain(first, siteCultures).Contains(second, StringComparer.Ordinal)
           || FallbackChain(second, siteCultures).Contains(first, StringComparer.Ordinal);

    private static List<string> FallbackChain(string culture, IReadOnlyList<SiteCultureInfo> siteCultures)
    {
        var chain = new List<string>();
        void Add(string value)
        {
            if (!chain.Contains(value, StringComparer.Ordinal))
                chain.Add(value);
        }

        if (culture.Length == 0)
        {
            Add(string.Empty);
            return chain;
        }

        Add(culture);
        foreach (var entry in CultureVariantResolver.CultureEntries(culture, siteCultures))
            Add(entry.Culture);
        Add(string.Empty);
        return chain;
    }

    public async Task<(bool Success, string? ErrorMessage, CMSRouteDTO? Route)> UpsertAsync(CMSRouteDTO route, CancellationToken ct = default)
    {
        if (route == null) throw new ArgumentNullException(nameof(route));

        route.Pattern = RoutePatternRules.Normalize(route.Pattern);
        route.Culture = SiteCultures.Normalize(route.Culture) ?? SiteCultures.DefaultCulture;

        if (RoutePatternRules.Validate(route.Pattern) is { } patternError)
            return (false, patternError, null);

        if (_adminReservations.GetConflict(route.Pattern) is { } reservedError)
            return (false, reservedError, null);

        // The row belongs to its owner's site (looked up past the site filter), else the current site.
        var owner = route.OwningContentNodeId;
        var ownerSite = owner.HasValue
            ? await _context.Set<ContentNode>().IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
                  .Where(n => n.Id == owner.Value).Select(n => (Guid?)n.SiteId).FirstOrDefaultAsync(ct)
            : null;
        route.SiteId = _context.SiteIdForNewRow(ownerSite);
        Guid? siteId = _context.SiteFilterEnabled ? route.SiteId : null;

        // A pattern whose first segment is an enabled culture would be read as that culture's URL prefix
        // (the transformer strips it), so it can never be served as a page path.
        if (EnabledCulturePrefix(route.Pattern, siteId) is { } culturePrefix)
            return (false, $"The route pattern '{route.Pattern}' starts with '{culturePrefix}', which is an enabled culture; rename the first segment.", null);

        var pattern = route.Pattern;
        var routeId = route.Id;
        var culture = route.Culture;

        // A row that holds this pattern under a *different* owner in this culture or an overlapping fallback culture
        // is a collision: never steal it (nor let one culture's literal row shadow another page's fallback URL).
        var conflictRouteNodeId = route.RouteNodeId;
        var conflict = await HasPatternConflictAsync(pattern, culture, siteId, row =>
            row.Id == routeId
            || (conflictRouteNodeId.HasValue && row.RouteNodeId == conflictRouteNodeId.Value)
            || (owner.HasValue
                ? row.OwningContentNodeId == owner.Value
                : row.OwningContentNodeId == null && string.Equals(row.Culture, culture, StringComparison.Ordinal)), ct);
        if (conflict)
            return (false, "This route pattern is already in use by another content item.", null);

        // A route item has one owner: its row under another owner is that owner's URL, never replaced here.
        if (route.RouteNodeId is { } routeNodeId
            && await _context.Set<CMSRouteDTO>().IgnoreQueryFilters(CmsQueryFilters.SiteOnly)
                   .AnyAsync(r => r.RouteNodeId == routeNodeId && r.OwningContentNodeId != owner, ct))
            return (false, "This route belongs to another content item.", null);

        // Replace only this route's own row(s): same (owner, pattern) identity, plus the row being
        // edited by id (covers a pattern rename, where the old pattern no longer matches). Another
        // culture's rows for the same route item are a different URL and stay untouched.
        var existing = new List<CMSRouteDTO>();

        if (routeId != Guid.Empty)
        {
            existing.AddRange(await _context.Set<CMSRouteDTO>()
                .Where(r => r.Id == routeId)
                .ToListAsync(ct));
        }

        // A projected row is identified by the route item it came from: a pattern edit replaces it.
        if (route.RouteNodeId.HasValue)
        {
            existing.AddRange(await _context.Set<CMSRouteDTO>()
                .Where(r => r.RouteNodeId == route.RouteNodeId.Value && r.Culture == culture)
                .ToListAsync(ct));
        }

        if (owner.HasValue)
        {
            existing.AddRange(await _context.Set<CMSRouteDTO>()
                .Where(r => r.Pattern == pattern && r.OwningContentNodeId == owner.Value && r.Culture == culture)
                .ToListAsync(ct));
        }
        else
        {
            existing.AddRange(await _context.Set<CMSRouteDTO>()
                .Where(r => r.Pattern == pattern && r.OwningContentNodeId == null && r.Culture == culture)
                .ToListAsync(ct));
        }

        existing = existing.GroupBy(r => r.Id).Select(g => g.First()).ToList();

        // The replace must be atomic: if the new row's insert loses a race for the pattern, the
        // delete of the old row(s) must roll back with it — otherwise the content's live route
        // disappears and the item goes dark. Both writes therefore share one transaction: the caller's when
        // one is open (a page publish projects all its routes in one; Npgsql has no nested transactions).
        if (route.Id == Guid.Empty)
            route.Id = Guid.NewGuid();

        var ambient = _context.Database.CurrentTransaction != null;
        await using var transaction = ambient ? null : await _context.Database.BeginTransactionAsync(ct);
        try
        {
            if (existing.Count > 0)
                _context.Set<CMSRouteDTO>().RemoveRange(existing);

            _context.Set<CMSRouteDTO>().Add(route);
            await _context.SaveChangesAsync(ct);
            if (transaction != null)
                await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Pattern is the only unique index on CMSRoutes; a concurrent insert that lost the race
            // to the same pattern surfaces here, even though the pre-check above saw no conflict.
            // The rollback restores the rows but not the change tracker; the context is scoped and
            // shared, so the abandoned changes are detached before the next SaveChanges replays them.
            // In a caller's transaction the failed statement has aborted it, so the caller must roll back.
            if (transaction != null)
                await transaction.RollbackAsync(ct);
            foreach (var removed in existing)
                _context.Entry(removed).State = EntityState.Detached;
            _context.Entry(route).State = EntityState.Detached;
            return (false, "This route pattern is already in use by another content item.", null);
        }
        _registry.Invalidate();
        return (true, null, route);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
        => await DeleteWhereAsync(r => r.Id == id, ct) > 0;

    public async Task<bool> DeleteByRouteNodeAsync(Guid routeNodeId, CancellationToken ct = default)
        => await DeleteWhereAsync(r => r.RouteNodeId == routeNodeId, ct) > 0;

    public async Task<int> DeleteByNodesAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct = default)
    {
        if (nodeIds.Count == 0) return 0;

        return await DeleteWhereAsync(
            r => (r.OwningContentNodeId != null && nodeIds.Contains(r.OwningContentNodeId.Value))
              || (r.RouteNodeId != null && nodeIds.Contains(r.RouteNodeId.Value)), ct);
    }

    public async Task<int> DeleteByOwningContentsAsync(IReadOnlyCollection<Guid> owningContentNodeIds, CancellationToken ct = default)
    {
        if (owningContentNodeIds.Count == 0) return 0;

        return await DeleteWhereAsync(
            r => r.OwningContentNodeId != null && owningContentNodeIds.Contains(r.OwningContentNodeId.Value), ct);
    }

    public async Task<int> DeleteByOwningContentsInCultureAsync(
        IReadOnlyCollection<Guid> owningContentNodeIds, string culture, CancellationToken ct = default)
    {
        if (owningContentNodeIds.Count == 0) return 0;

        culture = SiteCultures.Normalize(culture) ?? SiteCultures.DefaultCulture;
        return await DeleteWhereAsync(
            r => r.Culture == culture && r.OwningContentNodeId != null && owningContentNodeIds.Contains(r.OwningContentNodeId.Value), ct);
    }

    public async Task<bool> DeleteByOwningContentAsync(Guid owningContentNodeId, CancellationToken ct = default)
        => await DeleteWhereAsync(r => r.OwningContentNodeId == owningContentNodeId, ct) > 0;

    public async Task<bool> DeleteByOwningContentInCultureAsync(Guid owningContentNodeId, string culture, CancellationToken ct = default)
    {
        culture = SiteCultures.Normalize(culture) ?? SiteCultures.DefaultCulture;
        return await DeleteWhereAsync(r => r.OwningContentNodeId == owningContentNodeId && r.Culture == culture, ct) > 0;
    }

    /// <summary>The first pattern segment when it is an enabled non-default culture, else null.</summary>
    private string? EnabledCulturePrefix(string pattern, Guid? siteId)
    {
        if (_siteRegistry == null)
            return null;

        var segment = pattern.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (string.IsNullOrEmpty(segment))
            return null;

        return _siteRegistry.CulturesOf(siteId).Any(c => !c.IsDefault && string.Equals(c.Culture, segment, StringComparison.OrdinalIgnoreCase))
            ? segment
            : null;
    }

    /// <summary>Deletes the rows matching <paramref name="predicate"/> and invalidates the registry; returns how many.</summary>
    private async Task<int> DeleteWhereAsync(Expression<Func<CMSRouteDTO, bool>> predicate, CancellationToken ct)
    {
        var routes = await _context.Set<CMSRouteDTO>().Where(predicate).ToListAsync(ct);
        if (routes.Count == 0) return 0;

        _context.Set<CMSRouteDTO>().RemoveRange(routes);
        await _context.SaveChangesAsync(ct);
        _registry.Invalidate();
        return routes.Count;
    }


    internal static string? FindReservedParameter(string pattern) => RoutePatternRules.FindReservedParameter(pattern);

    internal static string NormalizePattern(string pattern) => RoutePatternRules.Normalize(pattern);

    internal static Dictionary<string, string>? TryMatchPattern(string pattern, string path)
    {
        if (pattern == path)
            return new Dictionary<string, string>();

        if (!pattern.Contains('{'))
            return null;

        var patternSegments = pattern.Trim('/').Split('/');
        var pathSegments = path.Trim('/').Split('/');

        if (patternSegments.Length != pathSegments.Length && !pattern.EndsWith("{**slug}") && !pattern.Contains("{**"))
        {
            var hasOptional = patternSegments.Any(s => s.EndsWith("?}"));
            if (!hasOptional && patternSegments.Length != pathSegments.Length)
                return null;
        }

        var routeValues = new Dictionary<string, string>();
        var minSegments = Math.Min(patternSegments.Length, pathSegments.Length);

        for (int i = 0; i < minSegments; i++)
        {
            var patternSeg = patternSegments[i];
            var pathSeg = pathSegments[i];

            if (patternSeg.StartsWith("{**"))
            {
                var paramName = ExtractParamName(patternSeg, 3);
                var remaining = string.Join("/", pathSegments.Skip(i));
                routeValues[paramName] = remaining;
                return routeValues;
            }

            if (patternSeg.StartsWith('{') && patternSeg.EndsWith('}'))
            {
                var isOptional = patternSeg.EndsWith("?}");
                var (paramName, constraint) = ParseParameter(patternSeg, 1);

                if (constraint != null && !ApplyConstraint(constraint, pathSeg))
                {
                    if (!isOptional)
                        return null;
                    continue;
                }

                if (isOptional && string.IsNullOrEmpty(pathSeg))
                    continue;

                routeValues[paramName] = pathSeg;
            }
            else if (patternSeg.Contains('{') && patternSeg.Contains('}'))
            {
                var result = TryMatchLiteralAndParamSegment(patternSeg, pathSeg);
                if (result == null) return null;
                foreach (var kvp in result)
                    routeValues[kvp.Key] = kvp.Value;
            }
            else
            {
                if (!string.Equals(patternSeg, pathSeg, StringComparison.OrdinalIgnoreCase))
                    return null;
            }
        }

        if (patternSegments.Length > pathSegments.Length)
        {
            for (int i = pathSegments.Length; i < patternSegments.Length; i++)
            {
                var seg = patternSegments[i];
                if (seg.EndsWith("?}") || seg == "{**slug}")
                    continue;
                return null;
            }
        }

        return routeValues;
    }

    private static (string name, string? constraint) ParseParameter(string segment, int start)
    {
        var content = segment.Substring(start, segment.Length - start - (segment.EndsWith("?}") ? 2 : 1));
        var colonIdx = content.IndexOf(':');
        if (colonIdx > 0)
            return (content.Substring(0, colonIdx), content.Substring(colonIdx + 1));
        return (content, null);
    }

    private static string ExtractParamName(string segment, int start)
    {
        return segment.Substring(start, segment.Length - start - 1);
    }

    private static bool ApplyConstraint(string constraint, string value)
    {
        if (constraint.StartsWith("regex(") && constraint.EndsWith(")"))
        {
            var pattern = constraint.Substring(6, constraint.Length - 7);
            try
            {
                return System.Text.RegularExpressions.Regex.IsMatch(value, pattern);
            }
            catch
            {
                return false;
            }
        }

        if (constraint == "int")
            return int.TryParse(value, out _);

        if (constraint == "long")
            return long.TryParse(value, out _);

        if (constraint == "guid")
            return Guid.TryParse(value, out _);

        if (constraint == "bool")
            return bool.TryParse(value, out _);

        return true;
    }

    private static Dictionary<string, string>? TryMatchLiteralAndParamSegment(string patternSeg, string pathSeg)
    {
        var patternParts = new List<(bool isParam, string value)>();
        var remaining = patternSeg;
        while (remaining.Length > 0)
        {
            if (remaining.StartsWith('{'))
            {
                var endIdx = remaining.IndexOf('}');
                if (endIdx < 0) return null;
                patternParts.Add((true, remaining.Substring(0, endIdx + 1)));
                remaining = remaining.Substring(endIdx + 1);
            }
            else
            {
                var braceIdx = remaining.IndexOf('{');
                if (braceIdx < 0)
                {
                    patternParts.Add((false, remaining));
                    remaining = string.Empty;
                }
                else
                {
                    patternParts.Add((false, remaining.Substring(0, braceIdx)));
                    remaining = remaining.Substring(braceIdx);
                }
            }
        }

        var routeValues = new Dictionary<string, string>();

        if (patternParts.Count == 2 && !patternParts[0].isParam && patternParts[1].isParam)
        {
            var prefix = patternParts[0].value;
            if (!pathSeg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return null;
            var paramValue = pathSeg.Substring(prefix.Length);
            var (paramName, constraint) = ParseParameter(patternParts[1].value, 1);
            if (constraint != null && !ApplyConstraint(constraint, paramValue))
                return null;
            routeValues[paramName] = paramValue;
            return routeValues;
        }

        if (patternParts.Count == 2 && patternParts[0].isParam && !patternParts[1].isParam)
        {
            var suffix = patternParts[1].value;
            if (!pathSeg.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return null;
            var paramValue = pathSeg.Substring(0, pathSeg.Length - suffix.Length);
            var (paramName, constraint) = ParseParameter(patternParts[0].value, 1);
            if (constraint != null && !ApplyConstraint(constraint, paramValue))
                return null;
            routeValues[paramName] = paramValue;
            return routeValues;
        }

        return null;
    }
}
