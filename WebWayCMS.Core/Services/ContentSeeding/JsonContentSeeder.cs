using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using Serilog;

using WebWayCMS.Content;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Forms;
using WebWayCMS.Models.Page;
using WebWayCMS.Models.PageLayout;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// Applies JSON content seed files by reusing the admin CRUD dispatch (handler registry → upsert view
/// model → field overlay → save → publish), so every current and future content type is covered with no
/// per-type code. Identity is tracked through the <see cref="IContentSeedRecordService"/> ledger: an item
/// is only re-applied when its content hash differs from the one recorded last time, so admin edits survive
/// reboots while shipped content changes take effect.
/// <para>
/// An item carrying a <see cref="ContentSeedItem.Zone"/> locator is a zone item: it is saved through the
/// handler's child dispatch into the zone the locator names (created on demand). Zone items apply after
/// every top-level item, in file order. A page's (or page layout's) own publish state is respected: at the end, the
/// <c>publish: true</c> items of each page or layout that is already live are published on their own (never the page,
/// so unrelated drafts stay pending); on an unpublished one they stay drafts until it is published.
/// </para>
/// <para>
/// Last, the current site's declared <see cref="ContentSeedSite.DefaultPageLayout"/> becomes its default page layout.
/// </para>
/// <para>
/// One run seeds one site, the current one, so a boot runs it once per site: it applies the documents marked
/// <see cref="ContentSeedDocument.EverySite"/>, those that name this site and, on the default site, those that name none.
/// References resolve through this site's own ledger rows.
/// </para>
/// </summary>
public sealed class JsonContentSeeder : IJsonContentSeeder
{
    private static readonly IQueryCollection EmptyQuery =
        new QueryCollection(new Dictionary<string, StringValues>());

    private static readonly HashSet<string> IdentityKeys =
        new(StringComparer.OrdinalIgnoreCase) { "nodeId", "expectedVersionNumber" };

    // A zone item's placement comes from its locator, never from its fields.
    private const string ZoneKeyField = "contentZoneNodeId";

    // The zone item content type: the only type a seed item with a 'zone' locator may name.
    private const string ZoneItemContentType = ContentRelationRegistry.ContentZoneItemContentType;

    // Key of the locator's owner (page or item) in the JSON node the @seed resolver walks.
    private const string OwnerKey = "owner";

    private enum ApplyOutcome
    {
        Applied,
        Skipped,
        Deferred,
    }

    private sealed record QueuedZoneItem(ContentSeedItem Item, ContentSeedSource Source, Guid NodeId, string Hash, ContentVariant Variant);

    // A resolved zone: its node and the page or page layout whose zone tree it belongs to.
    private sealed record ZoneTarget(Guid ZoneNodeId, Guid? PageNodeId);

    /// <summary>Per-run state: lookups that cannot change during a run, and the zone items awaiting publish.</summary>
    private sealed class SeedRun
    {
        public Dictionary<Guid, Guid?> ZonePages { get; } = new();

        public Dictionary<Guid, bool> PageExists { get; } = new();

        public Dictionary<Guid, bool> LayoutExists { get; } = new();

        public Dictionary<Guid, List<QueuedZoneItem>> ItemsToPublish { get; } = new();
    }

    private readonly IEnumerable<IContentSeedSourceProvider> _providers;
    private readonly IContentWriteHandlerRegistry _registry;
    private readonly IContentSeedRecordService _records;
    private readonly IContentVariantScope _variantScope;
    private readonly IReadOnlyList<IContentVariantAxis> _variantAxes;
    private readonly ContentSeedOptions _options;

    // Optional: a host wired without media support simply leaves @media: tokens alone. The shipped
    // admin registration always supplies one.
    private readonly ISeedMediaResolver? _mediaResolver;

    // Optional: without them zone items are warned about and skipped. The shipped admin registration
    // always supplies both.
    private readonly IContentZoneService? _zoneService;
    private readonly IPageModel? _pageModel;

    // Optional: without them layout locators and the site's default page layout are warned about and skipped.
    private readonly IPageLayoutModel? _layoutModel;
    private readonly ISiteService? _sites;
    private readonly ISiteContext? _siteContext;

    // Optional: without it (a bare host) every document applies to the current site.
    private readonly ISiteRegistry? _siteRegistry;
    private readonly IReadOnlyList<IContentSeedBlockHandler> _blockHandlers;
    private readonly ILogger _logger = Log.ForContext<JsonContentSeeder>();

    public JsonContentSeeder(
        IEnumerable<IContentSeedSourceProvider> providers,
        IContentWriteHandlerRegistry registry,
        IContentSeedRecordService records,
        IOptions<ContentSeedOptions> options,
        ISeedMediaResolver? mediaResolver = null,
        IContentZoneService? zoneService = null,
        IPageModel? pageModel = null,
        IPageLayoutModel? layoutModel = null,
        ISiteService? sites = null,
        ISiteContext? siteContext = null,
        IContentVariantScope? variantScope = null,
        IEnumerable<IContentVariantAxis>? variantAxes = null,
        ISiteRegistry? siteRegistry = null,
        IEnumerable<IContentSeedBlockHandler>? blockHandlers = null)
    {
        _providers = providers ?? throw new ArgumentNullException(nameof(providers));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _records = records ?? throw new ArgumentNullException(nameof(records));
        _variantScope = variantScope ?? new ContentVariantScope();
        _variantAxes = variantAxes?.ToList() ?? [];
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _mediaResolver = mediaResolver;
        _zoneService = zoneService;
        _pageModel = pageModel;
        _layoutModel = layoutModel;
        _sites = sites;
        _siteContext = siteContext;
        _siteRegistry = siteRegistry;
        _blockHandlers = blockHandlers?.ToList() ?? [];
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        // Seeded content is the CMS's own write: every save and publish passes the lifecycle gate as the system.
        using var system = SystemActorScope.Begin();
        if (!_options.Enabled)
        {
            _logger.Information("Skipping JSON content seeding because ContentSeed:Enabled is false.");
            return;
        }

        var documents = _providers
            .SelectMany(p => p.GetSources())
            .OrderBy(s => s.Name, StringComparer.Ordinal)
            .Select(source => (Source: source, Document: Deserialize(source)))
            .Where(d => d.Document != null)
            .Select(d => (d.Source, Document: d.Document!))
            .ToList();
        var targets = new SeedTargets(documents, _siteRegistry, _siteContext);

        var seenIds = new Dictionary<Guid, string>();
        var pending = new List<(ContentSeedItem Item, ContentSeedSource Source)>();
        var blocks = new List<(string Name, ContentSeedBlock Block)>();
        ContentSeedSite? site = null;

        foreach (var (source, document) in documents)
        {
            // The first block of the current site that names a layout counts.
            if (document.Site is { } declared && declared.Id != Guid.Empty && targets.IsCurrentSite(declared)
                && (site == null || (Blank(site.DefaultPageLayout) && site.Id == declared.Id)))
                site = declared;

            if (!targets.AppliesHere(document))
                continue;

            foreach (var (name, value) in document.Blocks ?? [])
            {
                if (!name.StartsWith('$'))
                    blocks.Add((name, new ContentSeedBlock(source, value)));
            }

            foreach (var item in document.Items ?? [])
            {
                if (seenIds.TryGetValue(item.Id, out var firstSource))
                    _logger.Warning("Duplicate content seed id '{SeedId}' in source '{Source}' (first seen in '{FirstSource}'); last write wins.", item.Id, source.Name, firstSource);
                else
                    seenIds[item.Id] = source.Name;

                foreach (var application in LanguageMatches(item, document))
                    pending.Add((application, source));
            }
        }

        // Zone items come after every top-level item, so a locator or config referencing seeded content
        // (pages, blocks, images) resolves in the first pass and file order decides each zone's order.
        // One retry loop covers both, so a top-level item may also reference a zone item.
        var run = new SeedRun();
        var ordered = pending.Where(p => p.Item.Zone == null).Concat(pending.Where(p => p.Item.Zone != null)).ToList();
        await ApplyPassesAsync(ordered, run, ct);
        await PublishZoneItemsAsync(run, ct);
        await ApplySiteDefaultPageLayoutAsync(site, ct);
        await ApplyBlocksAsync(blocks, ct);
    }

    /// <summary>
    /// Hands each kind of block to its <see cref="IContentSeedBlockHandler"/>, after the items so a block may reference them. A
    /// block no handler applies is warned about (a typo, or a module that is not installed); a failing handler is logged and
    /// does not stop the others.
    /// </summary>
    private async Task ApplyBlocksAsync(IReadOnlyList<(string Name, ContentSeedBlock Block)> blocks, CancellationToken ct)
    {
        foreach (var group in blocks.GroupBy(b => b.Name, StringComparer.OrdinalIgnoreCase))
        {
            var handler = _blockHandlers.FirstOrDefault(h => string.Equals(h.Block, group.Key, StringComparison.OrdinalIgnoreCase));
            if (handler == null)
            {
                foreach (var (name, block) in group)
                    _logger.Warning("Content seed source '{Source}' has a top-level '{Block}' that nothing applies; ignored.", block.Source.Name, name);
                continue;
            }
            try
            {
                await handler.ApplyAsync(group.Select(b => b.Block).ToList(), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Error(ex, "Applying the content seed's '{Block}' blocks failed.", group.Key);
            }
        }
    }

    /// <summary>
    /// Makes the declared site's <see cref="ContentSeedSite.DefaultPageLayout"/> the current site's default page layout
    /// (every boot: the seed owns it). An unresolved reference or an unknown layout is warned about and retried next
    /// boot; none declared changes nothing.
    /// </summary>
    private async Task ApplySiteDefaultPageLayoutAsync(ContentSeedSite? site, CancellationToken ct)
    {
        if (site == null || Blank(site.DefaultPageLayout))
            return;

        if (_sites == null || _siteContext?.SiteId is not { } siteId)
        {
            _logger.Warning("The content seed's site declares a default page layout but no site service or current site is available; it is not applied.");
            return;
        }

        var reference = site.DefaultPageLayout!.Trim();
        var holder = new JsonObject { [OwnerKey] = reference };
        var resolved = new Dictionary<Guid, Guid>();
        foreach (var seedId in SeedReferenceResolver.CollectReferences(holder))
        {
            if (await LookupReferenceAsync(seedId, ct) is { } refRecord && refRecord.NodeId != Guid.Empty)
                resolved[seedId] = refRecord.NodeId;
        }

        if (SeedReferenceResolver.Substitute(holder, resolved).Count > 0
            || !Guid.TryParse(holder[OwnerKey]!.GetValue<string>(), out var layoutNodeId))
        {
            _logger.Warning("The content seed's site default page layout '{Reference}' does not resolve to a seeded page layout; will retry next boot.", reference);
            return;
        }

        if (!await LayoutExistsAsync(layoutNodeId, null, ct))
        {
            _logger.Warning("The content seed's site default page layout '{Reference}' ({NodeId}) is not an existing page layout; it is not applied.", reference, layoutNodeId);
            return;
        }

        await _sites.SetDefaultPageLayoutAsync(siteId, layoutNodeId, ct);
    }

    /// <summary>
    /// The applications of an item: itself, unless its document matches by language
    /// (<c>"cultureMatch": "language"</c>). Then an item whose culture the site does not enable becomes one copy per
    /// enabled culture of the same written language (<see cref="SiteCultures.SameLanguage"/>: <c>zh-hans</c> never
    /// matches <c>zh-hant</c> or <c>zh-tw</c>), or nothing when none is enabled. So a shipped <c>fr</c> file applies
    /// to <c>fr-ca</c> when that is the only French enabled (the copy's culture makes the ledger key and the variant
    /// match), and to the bare variant on a French-default site; on a site with no French it is skipped quietly. An
    /// item whose culture is enabled applies as itself and also to each other enabled non-default culture of its
    /// language that cannot fall back to it (<c>fr-ca</c> when <c>fr</c> is admin-only, since an admin-only culture
    /// is never a fallback), but never to a more general culture (<c>fr-ca</c> text stays out of <c>fr</c>). An
    /// invalid tag keeps the ordinary path, so its warning still fires.
    /// </summary>
    private IEnumerable<ContentSeedItem> LanguageMatches(ContentSeedItem item, ContentSeedDocument document)
    {
        if (!string.Equals(document.CultureMatch, "language", StringComparison.OrdinalIgnoreCase)
            || Blank(item.Culture))
            return [item];

        // The enabled cultures are unknown (a bare host): keep the ordinary path.
        var cultures = _siteContext?.Cultures;
        if (cultures == null)
            return [item];

        var normalized = SiteCultures.Normalize(item.Culture);
        if (normalized == null)
            return [item];

        var variant = SiteCultures.ResolveVariantCulture(normalized, cultures);

        // The site's default culture: every other culture already falls back to it.
        if (variant == SiteCultures.DefaultCulture)
            return [item];

        var targets = cultures
            .Where(c => c.Culture != normalized && SiteCultures.SameLanguage(c.Culture, normalized))
            .Where(c => variant == null || NeedsOwnCopy(c, normalized, cultures))
            .Select(c => c.Culture)
            .ToList();

        if (variant != null)
            return [item, .. targets.Select(target => CopyForCulture(item, target))];

        if (targets.Count == 0)
        {
            _logger.Debug("Content seed item '{SeedId}' names culture '{Culture}' and no culture of that language is enabled on this site; skipping.", item.Id, normalized);
            return [];
        }

        return targets.Select(target => CopyForCulture(item, target));
    }

    /// <summary>
    /// Whether an enabled culture needs its own copy of an item seeded in another enabled culture of its language:
    /// not the default (it owns its own content), not a more general culture than the item's, and its read chain
    /// does not already reach the item's culture.
    /// </summary>
    private static bool NeedsOwnCopy(SiteCultureInfo culture, string itemCulture, IReadOnlyList<SiteCultureInfo> cultures)
        => !culture.IsDefault
           && !itemCulture.StartsWith(culture.Culture + "-", StringComparison.Ordinal)
           && !CultureVariantResolver.CultureEntries(culture.Culture, cultures).Exists(e => e.Culture == itemCulture);

    /// <summary>The same item applied in another culture: every field and locator is shared, only the culture differs.</summary>
    private static ContentSeedItem CopyForCulture(ContentSeedItem item, string culture)
        => new()
        {
            Id = item.Id,
            ContentType = item.ContentType,
            Publish = item.Publish,
            Fields = item.Fields,
            Zone = item.Zone,
            Culture = culture,
            Segment = item.Segment,
            VariantOf = item.VariantOf,
            Related = item.Related,
        };

    private async Task ApplyPassesAsync(
        List<(ContentSeedItem Item, ContentSeedSource Source)> pending,
        SeedRun run,
        CancellationToken ct)
    {
        // Deferred-retry pass: an item whose @seed reference has not been applied yet is retried after
        // every other item has had a chance to run, so file/source ordering never decides whether a
        // reference resolves. The loop stops when a pass makes no progress (empty, or every pending
        // item deferred again — cycles and permanently missing references).
        while (pending.Count > 0)
        {
            var deferred = new List<(ContentSeedItem Item, ContentSeedSource Source)>();

            // Once a zone item defers, the later items naming the same zone defer with it, so a zone's
            // items are always added in file order. A translation takes its default item's place instead of adding one, so it
            // neither blocks nor waits: blocking would hold back the very default item it waits for.
            var blockedZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (item, source) in pending)
            {
                var zoneKey = item.Zone == null || !Blank(item.VariantOf) ? null : ZoneKey(item.Zone);
                if (zoneKey != null && blockedZones.Contains(zoneKey))
                {
                    deferred.Add((item, source));
                    continue;
                }

                if (await ApplyItemAsync(item, source, run, ct) == ApplyOutcome.Deferred)
                {
                    deferred.Add((item, source));
                    if (zoneKey != null)
                        blockedZones.Add(zoneKey);
                }
            }

            if (deferred.Count == 0 || deferred.Count == pending.Count)
            {
                pending = deferred;
                break;
            }

            pending = deferred;
        }

        foreach (var (item, _) in pending)
            _logger.Warning("Content seed item '{SeedId}' has unresolved @seed reference(s); will retry next boot.", item.Id);
    }

    private async Task<ApplyOutcome> ApplyItemAsync(
        ContentSeedItem item,
        ContentSeedSource source,
        SeedRun run,
        CancellationToken ct)
    {
        if (item.Id == Guid.Empty)
        {
            _logger.Warning("Content seed item has no 'id'; skipping.");
            return ApplyOutcome.Skipped;
        }

        if (item.Fields.ValueKind == JsonValueKind.Undefined)
        {
            _logger.Warning("Content seed item '{SeedId}' has no 'fields' object; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        // A variant item is applied in its own write scope, so every read and save stamps the variant.
        if (SeedVariant(item) is not { } variant)
        {
            _logger.Warning("Content seed item '{SeedId}' has an invalid or not enabled 'culture' ({Culture}) or an unknown/invalid 'segment' ({Segment}); skipping.", item.Id, item.Culture, item.Segment);
            return ApplyOutcome.Skipped;
        }

        using var _ = _variantScope.Use(variant);

        var hash = ComputeHash(item);
        var record = variant == ContentVariant.Default
            ? await _records.GetAsync(item.Id, ct)
            : await _records.GetAsync(item.Id, variant.Culture, variant.Segment, ct);

        if (record is { RedactedUtc: not null })
        {
            _logger.Information("Content seed item '{SeedId}' was redacted; skipping so it does not restore the erased text.", item.Id);
            return ApplyOutcome.Skipped;
        }

        if (record != null && string.Equals(record.ContentHash, hash, StringComparison.Ordinal))
        {
            _logger.Debug("Content seed item '{SeedId}' is unchanged; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        var handler = _registry.GetHandler(item.ContentType);
        if (handler == null)
        {
            _logger.Warning("Content seed item '{SeedId}' references unknown content type '{ContentType}'; skipping.", item.Id, item.ContentType);
            return ApplyOutcome.Skipped;
        }

        // This exact content was saved on an earlier boot and only its publish failed: retry the publish
        // alone. Saving it again would mint another identical version on every boot until the publish works.
        // A node deleted since then falls through to an ordinary apply, which creates it again.
        if (item.Zone == null
            && record != null
            && string.Equals(record.ContentHash, PublishPendingHash(hash), StringComparison.Ordinal)
            && await handler.GetUpsertViewModelAsync(record.NodeId, EmptyQuery, ct) != null)
            return await PublishSavedAsync(item, source, handler, record.NodeId, hash, ct);

        if (item.Zone != null)
            return await ApplyZoneItemAsync(item, source, handler, record, hash, run, ct);

        // Only versioned content has a ContentNode identity the ledger can track. Non-versioned
        // types (cmsroutes, formcomponents) return no NodeId on save, so they are skipped up front
        // rather than recorded with a meaningless key.
        if (!handler.SupportsVersionHistory)
        {
            _logger.Warning("Content seed item '{SeedId}' references non-versioned content type '{ContentType}'; skipping.", item.Id, item.ContentType);
            return ApplyOutcome.Skipped;
        }

        // A translation targets the default item's node. The merge base is read from its own variant when it exists,
        // else from the default variant's current draft, so the default's non-varying fields (a page's controller,
        // its view) carry over and only the item's fields change. The variant is started inside the save itself, so a
        // save refused by validation never leaves a "Variant created" version behind and a successful apply mints one.
        Guid? translatedNodeId = null;
        if (!Blank(item.VariantOf))
        {
            translatedNodeId = await ResolveVariantOfAsync(item, variant, ct);
            if (translatedNodeId == null)
                return ApplyOutcome.Deferred;
        }

        object? existing = null;
        var existingNodeId = record?.NodeId ?? translatedNodeId;
        if (existingNodeId is { } node)
            existing = await GetUpsertForVariantAsync(handler, node, variant, ct);

        var overlay = ContentFieldMerger.TryGetObject(item.Fields);
        if (overlay == null)
        {
            _logger.Warning("Content seed item '{SeedId}' has a non-object 'fields' value; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        // The seeder owns identity: strip any id/version keys so a file can never trigger a
        // stale-version failure or hijack a node.
        StripIdentityKeys(overlay);

        if (await ResolveTokensAsync(item, source, overlay, null, ct) is { } tokenOutcome)
            return tokenOutcome;

        var (model, mergeError) = ContentFieldMerger.TryMerge(existing ?? handler.CreateEmptyUpsertViewModel(), overlay);
        if (model == null)
            return SkipUnmergeable(item, mergeError);

        if (item.Related is { Count: > 0 } && await ApplyRelatedAsync(item, existing, variant, ct) is { } relatedOutcome)
            return relatedOutcome;

        var result = await handler.SaveUpsertAsync(model, ct);
        if (!result.Success)
        {
            // Hash is deliberately NOT recorded, so the item is retried on the next boot. A field
            // error is a permanent content problem (e.g. an over-length or invalid field): retrying
            // can never fix it, so say so loudly instead of a warning that reads as transient.
            if (!string.IsNullOrEmpty(result.ErrorField))
                _logger.Error("Content seed item '{SeedId}' failed to save permanently: {ErrorMessage}; fix the seed file (the item is retried on every boot until then).", item.Id, result.ErrorMessage);
            else
                _logger.Warning("Content seed item '{SeedId}' failed to save: {ErrorMessage}; will retry next boot.", item.Id, result.ErrorMessage);
            return ApplyOutcome.Skipped;
        }

        var nodeId = result.NodeId ?? record?.NodeId ?? Guid.Empty;

        if (nodeId == Guid.Empty)
        {
            _logger.Warning("Content seed item '{SeedId}' saved without a node id; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        if (item.Publish && handler.SupportsPublishing)
            return await PublishSavedAsync(item, source, handler, nodeId, hash, ct);

        await RecordAsync(item, source, nodeId, hash, ct);
        return ApplyOutcome.Applied;
    }

    /// <summary>
    /// The upsert view model a seed item merges onto: its own variant's draft when it has one, else (a variant
    /// item's first apply) the default variant's current draft, so the store's first save starts the variant from it.
    /// </summary>
    /// <summary>
    /// Saves the targets of the item's <see cref="ContentSeedItem.Related"/> relations in its variant, each with the
    /// relation's fields overlaid. Null when every target saved; else the outcome that skips the item (retried on the
    /// next boot, since its hash is not recorded).
    /// </summary>
    private async Task<ApplyOutcome?> ApplyRelatedAsync(
        ContentSeedItem item, object? existing, ContentVariant variant, CancellationToken ct)
    {
        if (existing == null)
        {
            _logger.Warning("Content seed item '{SeedId}' sets 'related' but is new: only an existing item (or its translation) has relation targets; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        var relations = RelationProperties.Describe(existing.GetType());
        var values = RelationProperties.Read(existing);
        foreach (var (name, fields) in item.Related!)
        {
            var relation = relations.FirstOrDefault(r => r.Name == name);
            var targetHandler = relation == null ? null : _registry.GetHandler(relation.Attribute.TargetContentType);
            var targets = values.Where(v => v.Name == name).OrderBy(v => v.Ordinal).Select(v => v.TargetNodeId).ToList();
            // An object applies to every target; an array to the targets in order (null skips one).
            var perTarget = fields.ValueKind == JsonValueKind.Array
                ? fields.EnumerateArray().Take(targets.Count).ToList()
                : targets.Select(_ => fields).ToList();
            if (targetHandler == null || perTarget.Any(f => f.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null)))
            {
                _logger.Warning("Content seed item '{SeedId}' has a 'related' entry '{Relation}' that is not a relation of its type with a fields object (or an array of them); skipping.", item.Id, name);
                return ApplyOutcome.Skipped;
            }

            for (var i = 0; i < perTarget.Count; i++)
            {
                if (ContentFieldMerger.TryGetObject(perTarget[i]) is not { } overlay)
                    continue;
                StripIdentityKeys(overlay);
                var targetModel = await GetUpsertForVariantAsync(targetHandler, targets[i], variant, ct);
                var (merged, mergeError) = targetModel == null
                    ? (null, "the target no longer exists")
                    : ContentFieldMerger.TryMerge(targetModel, overlay);
                var saved = merged == null ? null : await targetHandler.SaveUpsertAsync(merged, ct);
                if (saved is not { Success: true })
                {
                    _logger.Warning("Content seed item '{SeedId}' could not save its '{Relation}' target {TargetNodeId}: {ErrorMessage}; will retry next boot.",
                        item.Id, name, targets[i], saved?.ErrorMessage ?? mergeError);
                    return ApplyOutcome.Skipped;
                }
            }
        }

        return null;
    }

    private async Task<object?> GetUpsertForVariantAsync(
        IContentWriteHandler handler, Guid nodeId, ContentVariant variant, CancellationToken ct)
    {
        var existing = await handler.GetUpsertViewModelAsync(nodeId, EmptyQuery, ct);
        if (existing != null || variant == ContentVariant.Default)
            return existing;

        using (_variantScope.Use(ContentVariant.Default))
            return await handler.GetUpsertViewModelAsync(nodeId, EmptyQuery, ct);
    }

    /// <summary>
    /// Publishes a saved top-level item and records its hash. On a failed publish the node is recorded
    /// with <see cref="PublishPendingHash"/>: the next boot then neither creates a duplicate node nor saves
    /// the unchanged content again — it only retries the publish (a changed seed item re-saves as usual).
    /// </summary>
    private async Task<ApplyOutcome> PublishSavedAsync(
        ContentSeedItem item, ContentSeedSource source, IContentWriteHandler handler, Guid nodeId, string hash, CancellationToken ct)
    {
        var publishResult = await handler.PublishAsync(nodeId, ct);
        if (!publishResult.Success)
        {
            await RecordAsync(item, source, nodeId, PublishPendingHash(hash), ct, published: false);
            _logger.Warning("Content seed item '{SeedId}' was saved as node {NodeId} but failed to publish: {ErrorMessage}; the publish is retried next boot.", item.Id, nodeId, publishResult.ErrorMessage);
            return ApplyOutcome.Skipped;
        }

        await RecordAsync(item, source, nodeId, hash, ct);
        return ApplyOutcome.Applied;
    }

    /// <summary>
    /// The ledger hash of an item whose content is saved but not yet published: the lowercase form of
    /// <see cref="ComputeHash"/>'s uppercase hex. It fits the same 64-character column, never equals a real
    /// hash (so the "unchanged" check does not skip the item), and still identifies the content it was saved with.
    /// </summary>
    private static string PublishPendingHash(string hash) => hash.ToLowerInvariant();

    private async Task<ApplyOutcome> ApplyZoneItemAsync(
        ContentSeedItem item,
        ContentSeedSource source,
        IContentWriteHandler handler,
        ContentSeedRecordDTO? record,
        string hash,
        SeedRun run,
        CancellationToken ct)
    {
        if (!string.Equals(handler.ContentType, ZoneItemContentType, StringComparison.OrdinalIgnoreCase))
        {
            _logger.Warning("Content seed item '{SeedId}' has a 'zone' but content type '{ContentType}' is not \"{ZoneItemContentType}\"; skipping.", item.Id, item.ContentType, ZoneItemContentType);
            return ApplyOutcome.Skipped;
        }

        if (_zoneService == null || _pageModel == null)
        {
            _logger.Warning("Content seed item '{SeedId}' is a zone item but no zone service or page model is registered; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        if (!Blank(item.Zone!.Name))
        {
            _logger.Warning("Content seed item '{SeedId}' names a global zone ('zone.name'), which no longer exists; put it in a page layout's zone instead ('zone.layout' + 'slot'). Skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        var locator = BuildLocator(item.Zone!);
        if (locator == null)
        {
            _logger.Warning("Content seed item '{SeedId}' has an invalid 'zone': set exactly one of 'page', 'layout' or 'item', with a 'slot'; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        var overlay = ContentFieldMerger.TryGetObject(item.Fields);
        if (overlay == null)
        {
            _logger.Warning("Content seed item '{SeedId}' has a non-object 'fields' value; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        StripIdentityKeys(overlay);
        foreach (var key in overlay.Select(p => p.Key).Where(k => string.Equals(k, ZoneKeyField, StringComparison.OrdinalIgnoreCase)).ToArray())
            overlay.Remove(key);

        if (await ResolveTokensAsync(item, source, overlay, locator, ct) is { } tokenOutcome)
            return tokenOutcome;

        var zone = await ResolveZoneAsync(item, locator, run, ct);
        if (zone == null)
            return ApplyOutcome.Skipped;

        // A translated zone item targets the default item's node; the store starts its variant inside the save.
        var variant = _variantScope.Current;
        Guid? translatedNodeId = null;
        if (!Blank(item.VariantOf))
        {
            translatedNodeId = await ResolveVariantOfAsync(item, variant, ct);
            if (translatedNodeId == null)
                return ApplyOutcome.Deferred;
        }

        // A changed locator moves the stored item before it is saved (the save then edits the moved draft).
        // A move is only possible within one page's zone tree, so anything else is left untouched (nothing
        // saved or recorded) and reported on every boot until the seed is fixed.
        var storedNodeId = record?.NodeId ?? translatedNodeId;
        var stored = storedNodeId is { } id ? await _zoneService.GetItemByNodeIdAsync(id, ct) : null;

        // This exact content was saved into this zone on an earlier boot and only its publish failed: queue the
        // publish alone. Saving it again would mint another identical version on every boot until it publishes.
        // A first boot has no ledger row yet (a translated item is only recorded once it saves), so there is
        // nothing pending: the save below runs. Without the record check the stored (default) item plus a
        // publish flag would dereference a null record and abort the whole run.
        if (stored != null
            && record != null
            && stored.ContentZoneNodeId == zone.ZoneNodeId
            && item.Publish
            && zone.PageNodeId is { } pendingPage
            && string.Equals(record.ContentHash, PublishPendingHash(hash), StringComparison.Ordinal))
        {
            QueueZonePublish(run, pendingPage, new QueuedZoneItem(item, source, stored.Version.Node.Id, hash, variant));
            return ApplyOutcome.Applied;
        }

        if (stored != null && stored.ContentZoneNodeId != zone.ZoneNodeId)
        {
            var storedPage = await GetZonePageAsync(stored.ContentZoneNodeId, run, ct);
            if (storedPage == null || storedPage != zone.PageNodeId)
            {
                _logger.Warning("Content seed item '{SeedId}' names a zone on a different page or page layout from where it is stored; a zone item can only move within one page or layout. Give it a new seed id to place it there. Skipping.", item.Id);
                return ApplyOutcome.Skipped;
            }

            var (moved, moveError) = await handler.MoveRelatedAsync(
                ZoneRelations.Zone, stored.Version.Node.Id, zone.ZoneNodeId, int.MaxValue, null, ct);
            if (!moved)
            {
                _logger.Warning("Content seed item '{SeedId}' could not be moved to its zone: {ErrorMessage}; skipping.", item.Id, moveError);
                return ApplyOutcome.Skipped;
            }
        }

        // The locator names the zone: it fills the item's zone relation (a create places it there; an
        // update never moves it, which the move above did).
        overlay[ZoneKeyField] = zone.ZoneNodeId.ToString();
        var existingNodeIdForForm = stored?.Version.Node.Id ?? translatedNodeId;
        var existing = existingNodeIdForForm is { } formNode
            ? await GetUpsertForVariantAsync(handler, formNode, variant, ct)
            : null;
        var (model, mergeError) = ContentFieldMerger.TryMerge(existing ?? handler.CreateEmptyUpsertViewModel(), overlay);
        if (model == null)
            return SkipUnmergeable(item, mergeError);

        var result = await handler.SaveUpsertAsync(model, ct);
        if (!result.Success)
        {
            // Hash is deliberately NOT recorded, so the item is retried on the next boot.
            _logger.Warning("Content seed item '{SeedId}' failed to save: {ErrorMessage}; will retry next boot.", item.Id, result.ErrorMessage);
            return ApplyOutcome.Skipped;
        }

        if (result.NodeId is not { } nodeId || nodeId == Guid.Empty)
        {
            _logger.Warning("Content seed item '{SeedId}' saved without a node id; skipping.", item.Id);
            return ApplyOutcome.Skipped;
        }

        if (item.Publish && zone.PageNodeId is { } page)
        {
            // A page-zone item is a draft until it is published. Record the node now (a nested item's locator
            // may reference it) with the publish-pending hash; the real hash is recorded by PublishZoneItemsAsync,
            // so a failed publish retries next boot against this same item, without saving it again.
            await RecordAsync(item, source, nodeId, PublishPendingHash(hash), ct, published: false);
            QueueZonePublish(run, page, new QueuedZoneItem(item, source, nodeId, hash, variant));
            return ApplyOutcome.Applied;
        }

        // A 'publish: false' item (or one in a zone whose root could not be resolved) stays a draft until its page or
        // layout is next published.
        await RecordAsync(item, source, nodeId, hash, ct);
        return ApplyOutcome.Applied;
    }

    private static void QueueZonePublish(SeedRun run, Guid pageNodeId, QueuedZoneItem item)
    {
        if (!run.ItemsToPublish.TryGetValue(pageNodeId, out var queued))
            run.ItemsToPublish[pageNodeId] = queued = [];
        queued.Add(item);
    }

    /// <summary>
    /// Publishes the queued <c>publish: true</c> zone items of every page or page layout that is live, item by item:
    /// the page or layout itself is never (re)published, so an unpublished one stays unpublished and an admin's other
    /// pending drafts on it stay pending. On one that is not live the items are left as drafts for its next publish.
    /// </summary>
    private async Task PublishZoneItemsAsync(SeedRun run, CancellationToken ct)
    {
        foreach (var (pageNodeId, pageItems) in run.ItemsToPublish)
        {
            // An item publishes in its own variant: a translated page's fr widgets go live with the fr page, not when
            // the default page publishes (and vice versa).
            foreach (var group in pageItems.GroupBy(i => i.Variant))
            {
                var variant = group.Key;
                var items = group.ToList();
                using var _ = _variantScope.Use(variant);

                // Read now, not cached: a page seeded in this same run may have been published after its items applied.
                var layoutHistory = _layoutModel != null && LayoutHandler() is { } layoutHandler
                    ? await layoutHandler.GetVersionHistoryViewModelAsync(pageNodeId, ct)
                    : null;
                var history = layoutHistory ?? await _pageModel!.GetVersionHistoryAsync(pageNodeId, ct);
                var liveInVariant = history != null && history.Versions.Any(v =>
                    v.IsPublished && v.Culture == variant.Culture && v.Segment == variant.Segment);
                if (!liveInVariant)
                {
                    _logger.Information("Page or page layout {PageNodeId} is not published in variant {Variant}; its seeded zone items stay drafts until it is.", pageNodeId, variant.Key);
                    foreach (var queued in items)
                        await RecordAsync(queued.Item, queued.Source, queued.NodeId, queued.Hash, ct);
                    continue;
                }

                var itemNodeIds = items.Select(i => i.NodeId).ToList();
                var result = layoutHistory != null
                    ? await _layoutModel!.PublishZoneItemsAsync(pageNodeId, itemNodeIds, ct)
                    : await _pageModel!.PublishZoneItemsAsync(pageNodeId, itemNodeIds, ct);
                if (result.Errors.Count > 0)
                    _logger.Warning("Publishing seeded zone items on page {PageNodeId} reported errors: {Errors}", pageNodeId, string.Join(" ", result.Errors));

                // An item that failed to publish keeps its publish-pending record and retries (the publish only) next boot. A route failure
                // on an item that did go live is not retried: re-applying the same seed could not fix it.
                var failed = result.FailedItemNodeIds.ToHashSet();
                foreach (var queued in items.Where(i => !failed.Contains(i.NodeId)))
                    await RecordAsync(queued.Item, queued.Source, queued.NodeId, queued.Hash, ct);
            }
        }
    }

    /// <summary>
    /// Validates a locator and returns the JSON node its owner reference is resolved in: <c>{ "owner": … }</c>.
    /// Null when the locator is invalid (not exactly one owner, or no slot).
    /// </summary>
    private static JsonObject? BuildLocator(ContentSeedZoneLocator zone)
    {
        var owners = new[] { zone.Page, zone.Layout, zone.Item }.Where(o => !Blank(o)).ToList();
        if (owners.Count != 1 || Blank(zone.Slot))
            return null;
        return new JsonObject { [OwnerKey] = owners[0] };
    }

    /// <summary>The raw (pre-resolution) identity of the zone a locator names, for ordering only.</summary>
    private static string ZoneKey(ContentSeedZoneLocator zone)
        => string.Join("|", zone.Page?.Trim(), zone.Layout?.Trim(), zone.Item?.Trim(), zone.Name?.Trim(), zone.Slot?.Trim());

    /// <summary>
    /// Resolves (creating on demand) the zone a locator names, after checking that its owner exists and is the
    /// right kind of node. Null — with a warning logged — when the owner is not a valid page, page layout or zone item.
    /// </summary>
    private async Task<ZoneTarget?> ResolveZoneAsync(ContentSeedItem item, JsonObject locator, SeedRun run, CancellationToken ct)
    {
        var zone = item.Zone!;
        if (!Guid.TryParse(locator[OwnerKey]!.GetValue<string>(), out var owner))
        {
            _logger.Warning("Content seed item '{SeedId}' has a 'zone' owner that is not a node id or @seed reference; skipping.", item.Id);
            return null;
        }

        if (!Blank(zone.Page))
        {
            if (!await PageExistsAsync(owner, run, ct))
            {
                _logger.Warning("Content seed item '{SeedId}' has a 'zone.page' ({Owner}) that is not an existing page; skipping.", item.Id, owner);
                return null;
            }

            var (pageZone, _) = await _zoneService!.GetOrCreateByPageSlotAsync(owner, zone.Slot!, ct);
            run.ZonePages[pageZone.Version.Node!.Id] = owner;
            return new ZoneTarget(pageZone.Version.Node!.Id, owner);
        }

        if (!Blank(zone.Layout))
        {
            if (!await LayoutExistsAsync(owner, run, ct))
            {
                _logger.Warning("Content seed item '{SeedId}' has a 'zone.layout' ({Owner}) that is not an existing page layout; skipping.", item.Id, owner);
                return null;
            }

            var (layoutZone, _) = await _zoneService!.GetOrCreateByPageSlotAsync(owner, zone.Slot!, ct);
            run.ZonePages[layoutZone.Version.Node!.Id] = owner;
            return new ZoneTarget(layoutZone.Version.Node!.Id, owner);
        }

        var ownerItem = await _zoneService!.GetItemByNodeIdAsync(owner, ct);
        if (ownerItem == null)
        {
            _logger.Warning("Content seed item '{SeedId}' has a 'zone.item' ({Owner}) that is not an existing zone item; skipping.", item.Id, owner);
            return null;
        }

        var page = await GetZonePageAsync(ownerItem.ContentZoneNodeId, run, ct);
        var (nested, _) = await _zoneService.GetOrCreateByItemSlotAsync(owner, zone.Slot!, ct);
        run.ZonePages[nested.Version.Node!.Id] = page;
        return new ZoneTarget(nested.Version.Node!.Id, page);
    }

    private async Task<bool> PageExistsAsync(Guid pageNodeId, SeedRun run, CancellationToken ct)
    {
        if (!run.PageExists.TryGetValue(pageNodeId, out var exists))
        {
            var history = await _pageModel!.GetVersionHistoryAsync(pageNodeId, ct);
            run.PageExists[pageNodeId] = exists = history != null && !history.Versions.Any(v => v.IsDeleted);
        }

        return exists;
    }

    private IContentWriteHandler? LayoutHandler() => _registry.GetHandler(PageLayoutModel.ContentTypeKey);

    /// <summary>True when <paramref name="layoutNodeId"/> is a page layout that is not deleted (memoized per run when given one).</summary>
    private async Task<bool> LayoutExistsAsync(Guid layoutNodeId, SeedRun? run, CancellationToken ct)
    {
        if (run != null && run.LayoutExists.TryGetValue(layoutNodeId, out var known))
            return known;

        var history = _layoutModel == null || LayoutHandler() is not { } handler
            ? null
            : await handler.GetVersionHistoryViewModelAsync(layoutNodeId, ct);
        var exists = history != null && !history.Versions.Any(v => v.IsDeleted);
        if (run != null)
            run.LayoutExists[layoutNodeId] = exists;
        return exists;
    }

    private async Task<Guid?> GetZonePageAsync(Guid zoneNodeId, SeedRun run, CancellationToken ct)
    {
        if (!run.ZonePages.TryGetValue(zoneNodeId, out var page))
            run.ZonePages[zoneNodeId] = page = await _zoneService!.GetParentPageNodeForZoneAsync(zoneNodeId, ct);
        return page;
    }

    /// <summary>
    /// Resolves the <c>@seed:</c> and <c>@media:</c> tokens in <paramref name="overlay"/> (and the zone
    /// <paramref name="locator"/>, when given) in place. Returns null when every token resolved, else the
    /// outcome the item should report.
    /// </summary>
    private async Task<ApplyOutcome?> ResolveTokensAsync(
        ContentSeedItem item,
        ContentSeedSource source,
        JsonObject overlay,
        JsonObject? locator,
        CancellationToken ct)
    {
        // Resolve @seed:{guid} references against the ledger before overlay. The hash is computed over
        // the raw item, so it never depends on generated node ids.
        var resolved = new Dictionary<Guid, Guid>();
        var references = SeedReferenceResolver.CollectReferences(overlay)
            .Concat(SeedReferenceResolver.CollectReferences(locator))
            .Distinct();
        foreach (var seedId in references)
        {
            var refRecord = await LookupReferenceAsync(seedId, ct);
            if (refRecord != null && refRecord.NodeId != Guid.Empty)
                resolved[seedId] = refRecord.NodeId;
        }

        var unresolved = SeedReferenceResolver.Substitute(overlay, resolved).Count
            + (locator == null ? 0 : SeedReferenceResolver.Substitute(locator, resolved).Count);
        if (unresolved > 0)
        {
            // Hash is deliberately NOT recorded, so the item is retried (later this run, or next boot).
            _logger.Debug("Content seed item '{SeedId}' references an unresolved @seed token; deferring.", item.Id);
            return ApplyOutcome.Deferred;
        }

        // Resolve @media:{path} tokens by storing the referenced file and substituting its hash.
        // An unresolvable path is not saved and not hash-recorded, so it retries on the next boot --
        // the same contract as an unresolved @seed reference.
        var unresolvedMedia = _mediaResolver == null
            ? []
            : await _mediaResolver.SubstituteAsync(overlay, source, ct);
        if (unresolvedMedia.Count > 0)
        {
            _logger.Warning("Content seed item '{SeedId}' references media that could not be loaded: {Paths}; will retry next boot.",
                item.Id, string.Join(", ", unresolvedMedia));
            return ApplyOutcome.Skipped;
        }

        return null;
    }

    /// <summary>
    /// The variant a seed item belongs to: its culture (normalized, empty for the default) and its segment. Null when
    /// the culture is not a plausible BCP 47 tag.
    /// </summary>
    private ContentVariant? SeedVariant(ContentSeedItem item)
    {
        var culture = Blank(item.Culture) ? string.Empty : SiteCultures.Normalize(item.Culture);
        if (culture == null)
            return null;

        // The default culture's own tag is the bare variant, and a culture the site has not enabled would mint a
        // version the site never reads: both are refused here (the item is skipped and retried until the seed is fixed).
        culture = SiteCultures.ResolveVariantCulture(culture, _siteContext?.Cultures);
        if (culture == null)
            return null;

        // A segment must fit the column and name a segment the registered segment axis offers; an unknown one would
        // mint versions no resolver reads.
        var segment = ContentSegments.Normalize(item.Segment);
        if (segment == null || !ContentVariantAxes.IsKnownSegment(segment, _variantAxes, _variantScope))
            return null;

        return new ContentVariant(culture, segment);
    }

    /// <summary>
    /// The ledger row an <c>@seed:</c> reference resolves: the default variant's row, else any variant's row (an item
    /// that exists only as a translation still produces the node a reference points at).
    /// </summary>
    private async Task<ContentSeedRecordDTO?> LookupReferenceAsync(Guid seedId, CancellationToken ct)
        => await _records.GetAsync(seedId, ct) ?? await _records.GetAnyAsync(seedId, ct);

    /// <summary>
    /// The node a variant item translates: the default ledger row of the seed id its <c>variantOf</c> names. Null —
    /// and the item deferred — while that default item has not been applied yet (or its id is malformed).
    /// </summary>
    private async Task<Guid?> ResolveVariantOfAsync(ContentSeedItem item, ContentVariant variant, CancellationToken ct)
    {
        var reference = item.VariantOf!.Trim();

        // A raw Guid is the node id the translation targets; an @seed: token names the seed item and is resolved
        // through the ledger (the default row, else any variant's).
        if (Guid.TryParse(reference, out var nodeId))
            return nodeId;

        var ids = SeedReferenceResolver.CollectReferences(new JsonObject { [OwnerKey] = reference });
        if (ids.Count != 1)
        {
            _logger.Warning("Content seed item '{SeedId}' has a 'variantOf' that is not a node id or one @seed reference; fix the seed file (retried until then).", item.Id);
            return null;
        }

        var seedId = ids.First();
        var record = await LookupReferenceAsync(seedId, ct);
        if (record == null || record.NodeId == Guid.Empty)
        {
            _logger.Debug("Content seed item '{SeedId}' waits for its 'variantOf' item {VariantOf}; deferring.", item.Id, seedId);
            return null;
        }

        return record.NodeId;
    }

    private async Task RecordAsync(
        ContentSeedItem item, ContentSeedSource source, Guid nodeId, string hash, CancellationToken ct, bool published = true)
    {
        var variant = SeedVariant(item) ?? ContentVariant.Default;
        await _records.UpsertAsync(new ContentSeedRecordDTO
        {
            SeedId = item.Id,
            Culture = variant.Culture,
            Segment = variant.Segment,
            ContentTypeKey = item.ContentType,
            NodeId = nodeId,
            ContentHash = hash,
            Source = source.Name,
            AppliedUtc = DateTime.UtcNow,
        }, ct);

        // A pending publish is reported by its caller's warning, not as a seeded item.
        if (published)
            _logger.Information("Seeded content item '{ContentType}' with seed id '{SeedId}' as node {NodeId}.", item.ContentType, item.Id, nodeId);
    }

    private static bool Blank(string? value) => string.IsNullOrWhiteSpace(value);

    private ContentSeedDocument? Deserialize(ContentSeedSource source)
    {
        try
        {
            return JsonSerializer.Deserialize<ContentSeedDocument>(source.Json, ContentFieldMerger.JsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.Warning(ex, "Malformed content seed JSON in source '{Source}'; skipping.", source.Name);
            return null;
        }
    }

    /// <summary>
    /// A seed item whose fields do not merge (e.g. a misspelled field name) is a permanent content problem:
    /// logged as an error and skipped without recording its hash, so it is retried until the file is fixed.
    /// </summary>
    private ApplyOutcome SkipUnmergeable(ContentSeedItem item, string? error)
    {
        _logger.Error("Content seed item '{SeedId}' was not saved: {ErrorMessage} Fix the seed file (the item is retried on every boot until then).", item.Id, error);
        return ApplyOutcome.Skipped;
    }

    private static void StripIdentityKeys(JsonObject overlay)
    {
        foreach (var key in overlay.Select(p => p.Key).ToArray())
        {
            if (IdentityKeys.Contains(key))
                overlay.Remove(key);
        }
    }

    private static string ComputeHash(ContentSeedItem item)
    {
        var canonical = JsonSerializer.SerializeToNode(item)!.ToJsonString();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
