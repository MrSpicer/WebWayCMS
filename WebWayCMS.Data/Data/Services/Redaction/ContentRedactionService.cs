using System.Reflection;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Slugs;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services.Redaction;

/// <summary>
/// The default <see cref="IContentRedactionService"/>. Runs through <see cref="IContentLifecycle"/> as a
/// <see cref="ContentLifecycleAction.Redact"/> (all or nothing, one transaction), rewrites every version of the item (a page's
/// route items included)
/// across variants and states, and updates its routes (with the URLs built on them), page history and the seed ledger without ever logging the text.
/// </summary>
public sealed class ContentRedactionService : IContentRedactionService
{
    public const int MaxSearchLength = 500;
    public const int MaxReplacementLength = 500;
    public const string NotFoundMessage = "Content item not found.";
    public const string SameTextMessage = "The replacement must differ from the text to redact.";
    public const string NoVersionsMessage = "This content type has no versions to redact.";
    public const string InvalidSearchMessage = "Enter the text to redact (at most 500 characters).";
    public const string InvalidReplacementMessage = "The replacement can be at most 500 characters.";

    /// <summary>The content type key of a page's route items.</summary>
    private const string RouteItemType = "routes";

    private static readonly HashSet<string> TechnicalProperties = new(StringComparer.Ordinal)
    {
        "ComponentName", "ControllerName", "ViewName", "Culture", "Segment", "ContentTypeKey", "VersionId",
    };

    private readonly CmsDbContext _context;
    private readonly IContentTypeRegistry _contentTypes;
    private readonly IContentLifecycle _lifecycle;
    private readonly IContentChangeRecorder _changes;
    private readonly ICMSRouteService _routes;
    private readonly IReadOnlyList<IContentRedactionHook> _hooks;
    private readonly IContentActorContext? _actors;
    private readonly ILogger _logger = Log.ForContext<ContentRedactionService>();

    public ContentRedactionService(
        CmsDbContext context,
        IContentTypeRegistry contentTypes,
        IContentLifecycle lifecycle,
        IContentChangeRecorder changes,
        ICMSRouteService routes,
        IEnumerable<IContentRedactionHook>? hooks = null,
        IContentActorContext? actors = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _contentTypes = contentTypes ?? throw new ArgumentNullException(nameof(contentTypes));
        _lifecycle = lifecycle ?? throw new ArgumentNullException(nameof(lifecycle));
        _changes = changes ?? throw new ArgumentNullException(nameof(changes));
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _hooks = hooks?.ToList() ?? [];
        _actors = actors;
    }

    public async Task<ContentRedactionResult> RedactAsync(
        string contentType, Guid nodeId, string searchText, string replacement, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(searchText);
        ArgumentNullException.ThrowIfNull(replacement);
        if (string.IsNullOrWhiteSpace(searchText) || searchText.Length > MaxSearchLength)
            return ContentRedactionResult.Fail(InvalidSearchMessage);
        if (replacement.Length > MaxReplacementLength)
            return ContentRedactionResult.Fail(InvalidReplacementMessage);
        if (string.Equals(searchText, replacement, StringComparison.Ordinal))
            return ContentRedactionResult.Fail(SameTextMessage);

        ContentRedactionResult result;
        try
        {
            result = await _lifecycle.RunAsync(
                new ContentOperation(ContentLifecycleAction.Redact, contentType, nodeId),
                token => RedactCoreAsync(contentType, nodeId, searchText, replacement, token),
                ContentRedactionResult.Fail,
                ct);
        }
        catch (RedactionBlockedException blocked)
        {
            return ContentRedactionResult.Fail(blocked.Message);
        }

        if (result.Success && _actors?.Current.UserId is { } actor)
            _logger.Information(
                "Personal data redacted in {ContentType} {NodeId} ({Versions} version(s)) by {UserId}",
                contentType, nodeId, result.VersionsChanged, actor);
        return result;
    }

    private async Task<ContentRedactionResult> RedactCoreAsync(
        string contentType, Guid nodeId, string searchText, string replacement, CancellationToken ct)
    {
        var node = await _context.Set<ContentNode>().FirstOrDefaultAsync(n => n.Id == nodeId, ct);
        if (node == null || !string.Equals(node.ContentTypeKey, contentType, StringComparison.OrdinalIgnoreCase))
            return ContentRedactionResult.Fail(NotFoundMessage);
        if (_contentTypes.Get(node.ContentTypeKey) == null)
            return ContentRedactionResult.Fail(NoVersionsMessage);

        var versions = await VersionsAsync([nodeId], ct);
        if (versions.Count == 0)
            return ContentRedactionResult.Fail(NoVersionsMessage);
        // A page's route items are part of it: left as they were, its next publish would write the text back to its routes.
        var owned = versions.SelectMany(v => v.Relations).Where(r => r.Kind == RelationKind.Owned).Select(r => r.TargetNodeId).ToList();
        var routeItems = await _context.Set<ContentNode>()
            .Where(n => owned.Contains(n.Id) && n.ContentTypeKey == RouteItemType)
            .Select(n => n.Id).ToListAsync(ct);
        versions.AddRange(await VersionsAsync(routeItems, ct));

        var occurrences = 0;
        var changed = new List<(ContentVersion Version, string ContentType)>();
        foreach (var version in versions)
        {
            var descriptor = _contentTypes.Get(version.NodeId == nodeId ? node.ContentTypeKey : RouteItemType)!;
            var before = occurrences;
            version.Title = Replace(version.Title, searchText, replacement, ref occurrences);
            var replacedSlug = Replace(version.Slug, searchText, replacement, ref occurrences);
            if (!string.Equals(replacedSlug, version.Slug, StringComparison.Ordinal))
                version.Slug = SlugNormalizer.Normalize(replacedSlug);
            version.ChangeNote = version.ChangeNote == null ? null : Replace(version.ChangeNote, searchText, replacement, ref occurrences);
            foreach (var field in version.CustomFields)
                field.Value = RedactionText.ReplaceJson(field.Value, searchText, replacement, ref occurrences);
            foreach (var relation in version.Relations)
                relation.Qualifier = Replace(relation.Qualifier, searchText, replacement, ref occurrences);

            var dto = await _context.FindAsync(descriptor.ClrType, [version.Id], ct);
            if (dto != null)
                RewriteStrings(dto, searchText, replacement, ref occurrences);

            if (occurrences > before)
                changed.Add((version, descriptor.Key));
        }

        if (occurrences > 0)
        {
            var seedRows = await _context.Set<ContentSeedRecordDTO>().Where(r => r.NodeId == nodeId || routeItems.Contains(r.NodeId)).ToListAsync(ct);
            foreach (var row in seedRows)
                row.RedactedUtc = DateTime.UtcNow;
        }
        await _context.SaveChangesAsync(ct);

        if (occurrences > 0)
        {
            if (await new RedactionRouteRewriter(_context, _routes).RewriteAsync(node, searchText, replacement, ct) is { } refused)
                throw new RedactionBlockedException(refused);
            if (_hooks.Count > 0)
            {
                var versionIds = versions.Select(v => v.Id).ToList();
                foreach (var hook in _hooks)
                    await hook.RedactAsync(nodeId, versionIds, searchText, replacement, ct);
                await _context.SaveChangesAsync(ct);
            }
        }

        foreach (var (version, type) in changed)
            await _changes.RecordAsync(new ContentChange(
                version.NodeId, type, version.Id, Guid.Empty, ContentChangeKind.Redacted,
                new ContentVariant(version.Culture, version.Segment)), ct);

        return ContentRedactionResult.Ok(changed.Count, occurrences);
    }

    private Task<List<ContentVersion>> VersionsAsync(IReadOnlyCollection<Guid> nodeIds, CancellationToken ct)
        => _context.Set<ContentVersion>()
            .Where(v => nodeIds.Contains(v.NodeId))
            .OrderBy(v => v.NodeId).ThenBy(v => v.Culture).ThenBy(v => v.Segment).ThenBy(v => v.VersionNumber)
            .ToListAsync(ct);

    private static string Replace(string? value, string search, string replacement, ref int count)
        => RedactionText.Replace(value, search, replacement, ref count);

    private void RewriteStrings(object dto, string search, string replacement, ref int occurrences)
    {
        foreach (var property in dto.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.PropertyType != typeof(string) || !property.CanRead || !property.CanWrite
                || TechnicalProperties.Contains(property.Name))
                continue;
            if (property.GetValue(dto) is not string value || value.Length == 0)
                continue;
            var updated = property.Name.EndsWith("Json", StringComparison.Ordinal)
                ? RedactionText.ReplaceJson(value, search, replacement, ref occurrences)
                : RedactionText.Replace(value, search, property.Name == nameof(RouteDTO.Pattern) ? UrlText(replacement) : replacement, ref occurrences);
            if (!string.Equals(updated, value, StringComparison.Ordinal))
                property.SetValue(dto, updated);
        }
    }

    /// <summary>The replacement as it can stand in a URL pattern: as typed when it is made of plain URL characters, else as a slug.</summary>
    private static string UrlText(string replacement)
        => replacement.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? replacement : SlugNormalizer.Normalize(replacement);

    private sealed class RedactionBlockedException(string message) : Exception(message);
}
