using System.Linq.Expressions;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Reads the components (<see cref="IComponentContent"/>) of versions from their rows: a page's page type, a zone item's widget.
/// Only the names are read, never the rows' settings.
/// </summary>
internal static class ContentComponents
{
    private static readonly IReadOnlyList<Source> Sources =
    [
        new Source<PageDTO>("pages", PermissionTargetKind.PageType, p => new Row { VersionId = p.VersionId, Key = p.ControllerName }),
        new Source<ContentZoneItemDTO>("contentzoneitems", PermissionTargetKind.Widget, i => new Row { VersionId = i.VersionId, Key = i.ComponentName }),
    ];

    /// <summary>The kind of component <paramref name="contentType"/>'s items have; null for a type without components.</summary>
    public static PermissionTargetKind? KindOf(string contentType) => SourceOf(contentType)?.Kind;

    /// <summary>The component of each of <paramref name="versions"/> (with its content type) that has one.</summary>
    public static async Task<IReadOnlyDictionary<Guid, (PermissionTargetKind Kind, string Key)>> OfVersionsAsync(
        CmsDbContext context, IEnumerable<(Guid VersionId, string ContentType)> versions, CancellationToken ct)
    {
        var components = new Dictionary<Guid, (PermissionTargetKind, string)>();
        foreach (var group in versions.GroupBy(v => SourceOf(v.ContentType)))
        {
            if (group.Key is not { } source)
                continue;
            var ids = group.Select(v => v.VersionId).ToList();
            foreach (var row in await source.Rows(context).Where(r => ids.Contains(r.VersionId)).ToListAsync(ct))
                components[row.VersionId] = (source.Kind, row.Key);
        }
        return components;
    }

    /// <summary>The items of <paramref name="contentType"/> with a current draft, in any variant, of one of <paramref name="keys"/>.</summary>
    public static async Task<IReadOnlyList<Guid>> NodesOfAsync(
        CmsDbContext context, string contentType, IEnumerable<string> keys, CancellationToken ct)
    {
        if (SourceOf(contentType) is not { } source)
            return [];
        var names = keys.Select(k => k.ToLowerInvariant()).Distinct().ToList();
        return await source.Rows(context)
            .Where(r => names.Contains(r.Key.ToLower()))
            .Join(context.Set<ContentVersion>().AsNoTracking().Where(v => v.IsCurrentDraft), r => r.VersionId, v => v.Id, (r, v) => v.NodeId)
            .Distinct()
            .ToListAsync(ct);
    }

    private static Source? SourceOf(string contentType)
        => Sources.FirstOrDefault(s => string.Equals(s.ContentType, contentType, StringComparison.OrdinalIgnoreCase));

    /// <summary>A version and its component's name.</summary>
    private sealed class Row
    {
        public Guid VersionId { get; init; }

        public string Key { get; init; } = string.Empty;
    }

    /// <summary>Where a content type's components are read.</summary>
    private abstract class Source(string contentType, PermissionTargetKind kind)
    {
        public string ContentType { get; } = contentType;

        public PermissionTargetKind Kind { get; } = kind;

        public abstract IQueryable<Row> Rows(CmsDbContext context);
    }

    /// <inheritdoc />
    private sealed class Source<T>(string contentType, PermissionTargetKind kind, Expression<Func<T, Row>> row)
        : Source(contentType, kind) where T : class, IComponentContent
    {
        public override IQueryable<Row> Rows(CmsDbContext context) => context.Set<T>().AsNoTracking().Select(row);
    }
}
