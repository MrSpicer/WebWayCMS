using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Models.Dashboard;

/// <inheritdoc cref="IDashboardModel"/>
/// <remarks>
/// Every content type comes from <see cref="IContentTypeRegistry"/> (CMS and host types alike), named, iconed and
/// ordered by its published registration. The Content section holds exactly what the navbar's Content dropdown
/// lists (a published registration, an admin handler, not an <see cref="AdminNavigationGroups"/> Advanced type);
/// every other type, store-only ones included, goes in System. The Create New and Manage quick actions and Recent
/// Changes cover the Content section only. Each Dashboard widget calls its own method; the described types are
/// memoized, so a page showing several widgets reads the registrations and counts once.
/// </remarks>
public sealed class DashboardModel : IDashboardModel
{
    /// <summary>The icon of a type whose registration names none.</summary>
    public const string DefaultIconClass = "fas fa-cube";

    /// <summary>How many Recent Changes rows the dashboard shows.</summary>
    public const int RecentCount = 10;

    private readonly IContentTypeRegistry _contentTypes;
    private readonly IContentTypeRegistrationService _registrations;
    private readonly IAdminHandlerRegistry _handlers;
    private readonly IContentOverviewService _overview;
    private readonly ICMSRouteService _routes;
    private readonly IUserAdminService _users;
    private readonly IMediaSummarySource? _media;
    private readonly ISiteService? _sites;
    private readonly ISiteContext? _siteContext;
    private readonly IContentVariantScope? _variantScope;
    private readonly IContentLifecycle? _lifecycle;
    private Task<IReadOnlyList<TypeEntry>>? _types;

    public DashboardModel(
        IContentTypeRegistry contentTypes,
        IContentTypeRegistrationService registrations,
        IAdminHandlerRegistry handlers,
        IContentOverviewService overview,
        ICMSRouteService routes,
        IUserAdminService users,
        IMediaSummarySource? media = null,
        ISiteService? sites = null,
        ISiteContext? siteContext = null,
        IContentVariantScope? variantScope = null,
        IContentLifecycle? lifecycle = null)
    {
        _contentTypes = contentTypes ?? throw new ArgumentNullException(nameof(contentTypes));
        _registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
        _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
        _overview = overview ?? throw new ArgumentNullException(nameof(overview));
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _media = media;
        _sites = sites;
        _siteContext = siteContext;
        _variantScope = variantScope;
        _lifecycle = lifecycle;
    }

    /// <summary>
    /// The admin's selected variant: the Dashboard's counts and Recent Changes cover the selected culture (the
    /// cards add "n not translated"); the default variant keeps the whole-item counts.
    /// </summary>
    private ContentVariant Variant => _variantScope?.Current ?? ContentVariant.Default;

    public async Task<DashboardQuickActions> GetQuickActionsAsync(CancellationToken ct = default)
    {
        var content = Content(await TypesAsync(ct));
        return new DashboardQuickActions(
            CreateLinks(content),
            content.Select(t => new DashboardLink(t.Card.Name, t.Card.Href!, t.Card.IconClass)).ToList());
    }

    public async Task<DashboardRecentChanges> GetRecentChangesAsync(bool everyLanguage = false, CancellationToken ct = default)
    {
        var content = Content(await TypesAsync(ct));

        // The overview matches keys case-insensitively, so every row's type is one of these.
        var contentByKey = content.ToDictionary(t => t.Card.Key, StringComparer.OrdinalIgnoreCase);
        var variant = Variant;
        var recentRows = everyLanguage
            ? await _overview.GetRecentlyChangedAsync(contentByKey.Keys, RecentCount, ct)
            : await _overview.GetRecentlyChangedInVariantAsync(variant, contentByKey.Keys, RecentCount, ct);
        var recent = recentRows
            .Select(r =>
            {
                var type = contentByKey[r.ContentTypeKey];
                return new DashboardRecentItem(
                    r.Title, type.SingularName, r.ChangeNote, r.State, r.ChangedUtc, r.IsLive,
                    EditHref(type.Card.Key, r, variant), r.Culture, r.Segment);
            })
            .ToList();
        return new DashboardRecentChanges(recent, CreateLinks(content).FirstOrDefault());
    }

    /// <summary>How many in-review drafts the Awaiting Review widget weighs (it shows those the user may approve).</summary>
    public const int ReviewCandidateCount = 50;

    public async Task<IReadOnlyList<DashboardRecentItem>> GetAwaitingReviewAsync(CancellationToken ct = default)
    {
        if (_lifecycle == null)
            return [];
        var content = Content(await TypesAsync(ct));
        var contentByKey = content.ToDictionary(t => t.Card.Key, StringComparer.OrdinalIgnoreCase);
        var variant = Variant;
        var items = new List<DashboardRecentItem>();
        foreach (var row in await _overview.GetInReviewAsync(variant, contentByKey.Keys, ReviewCandidateCount, ct))
        {
            // The gate decides, so an author without "approve own changes" does not see their own submission.
            var operation = new ContentOperation(ContentLifecycleAction.Approve, row.ContentTypeKey, row.NodeId);
            if (!(await _lifecycle.AuthorizeAsync(operation, ct)).Allowed)
                continue;
            var type = contentByKey[row.ContentTypeKey];
            items.Add(new DashboardRecentItem(
                row.Title, type.SingularName, row.ChangeNote, row.State, row.ChangedUtc, row.IsLive,
                EditHref(type.Card.Key, row, variant), row.Culture, row.Segment));
            if (items.Count == RecentCount)
                break;
        }
        return items;
    }

    /// <summary>
    /// A recent change's Edit link. An item's own screens keep its segment, so the link carries it. A change in
    /// another language than the selected one carries that language's <c>?culture=</c> (the same query-culture
    /// machinery a preview link uses, so the link opens the item in the language that changed) — in the selected
    /// language the cookie selects it and the link stays bare.
    /// </summary>
    private string EditHref(string contentTypeKey, RecentContentItem row, ContentVariant selected)
    {
        var href = $"/wadmin/{contentTypeKey}/edit/{row.NodeId}";
        var query = new List<string>();

        var rowVariant = new ContentVariant(row.Culture, row.Segment);
        if (rowVariant != selected)
        {
            // The default variant's own tag (e.g. "en") comes from the site's cultures; without them, only a
            // named culture can be targeted.
            var tag = row.Culture.Length > 0
                ? row.Culture
                : _siteContext?.Cultures.FirstOrDefault(c => c.IsDefault)?.Culture;
            if (tag?.Length > 0)
                query.Add($"culture={Uri.EscapeDataString(tag)}");
        }
        if (row.Segment.Length > 0)
            query.Add($"segment={Uri.EscapeDataString(row.Segment)}");

        return query.Count == 0 ? href : href + "?" + string.Join("&", query);
    }

    public async Task<IReadOnlyList<DashboardContentTypeCard>> GetContentTypesAsync(CancellationToken ct = default)
        => Content(await TypesAsync(ct)).Select(t => t.Card).ToList();

    public async Task<IReadOnlyList<DashboardContentTypeCard>> GetSystemTypesAsync(CancellationToken ct = default)
        => (await TypesAsync(ct)).Where(t => !t.IsContent).Select(t => t.Card).ToList();

    public async Task<DashboardSiteSummary> GetSiteSummaryAsync(CancellationToken ct = default)
    {
        var routeCount = (await _routes.GetActiveRoutesAsync(ct)).Count;
        var userSummary = new DashboardUserSummary(
            await CountUsersAsync(UserStatus.Active, ct),
            await CountUsersAsync(UserStatus.Unconfirmed, ct),
            await CountUsersAsync(UserStatus.Locked, ct));
        var media = _media != null ? await _media.GetSummaryAsync(ct) : null;
        var images = (await TypesAsync(ct)).FirstOrDefault(t => string.Equals(t.Card.Key, "images", StringComparison.OrdinalIgnoreCase));
        return new DashboardSiteSummary(routeCount, userSummary, media, images?.Card.Href)
        {
            SiteName = await CurrentSiteNameAsync(ct)
        };
    }

    private async Task<string?> CurrentSiteNameAsync(CancellationToken ct)
        => _sites != null && _siteContext?.SiteId is { } siteId
            ? (await _sites.GetAsync(siteId, ct))?.Name
            : null;

    /// <summary>Every registered type, described and ordered; built once per model (one per request).</summary>
    private Task<IReadOnlyList<TypeEntry>> TypesAsync(CancellationToken ct)
        => _types ??= DescribeTypesAsync(ct);

    private async Task<IReadOnlyList<TypeEntry>> DescribeTypesAsync(CancellationToken ct)
    {
        var published = await _registrations.GetPublishedByKeyAsync(ct);
        // The selected culture's counts (plus "n not translated"); the default variant keeps the whole-item counts.
        var counts = Variant == ContentVariant.Default
            ? await _overview.GetCountsByTypeAsync(ct)
            : await _overview.GetVariantCountsByTypeAsync(Variant, ct);

        return _contentTypes.All
            .Select(d => Describe(d, published, counts))
            .OrderBy(t => t.Order)
            .ThenBy(t => t.Card.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<TypeEntry> Content(IReadOnlyList<TypeEntry> types) => types.Where(t => t.IsContent).ToList();

    private static List<DashboardLink> CreateLinks(IEnumerable<TypeEntry> content)
        => content
            .Select(t => new DashboardLink("New " + t.SingularName, $"/wadmin/{t.Card.Key}/create", "fas fa-plus"))
            .ToList();

    private TypeEntry Describe(
        ContentTypeDescriptor descriptor,
        IReadOnlyDictionary<string, Data.Models.ContentTypeRegistrationDTO> published,
        IReadOnlyDictionary<string, ContentTypeCounts> counts)
    {
        var key = descriptor.Key;
        var handler = _handlers.GetHandler(key);
        published.TryGetValue(key, out var registration);

        // The names a new registration would start with (the boot sync's order): descriptor, handler, CLR type.
        var defaultName = descriptor.DisplayName ?? handler?.DisplayName ?? ContentTypeDescriptor.DeriveDisplayName(descriptor.ClrType);
        var singular = published.DisplayNameOr(key, defaultName);
        var plural = published.PluralDisplayNameOr(key, descriptor.PluralDisplayName ?? ContentTypeDescriptor.Pluralize(defaultName));
        var icon = string.IsNullOrWhiteSpace(registration?.IconClass) ? DefaultIconClass : registration.IconClass;

        var card = new DashboardContentTypeCard(
            key, plural, icon, handler != null ? "/wadmin/" + key : null, counts.GetValueOrDefault(key, ContentTypeCounts.Empty));
        var isContent = registration != null && handler != null && !AdminNavigationGroups.IsAdvanced(key);
        return new TypeEntry(card, singular, registration?.Order ?? int.MaxValue, isContent);
    }

    private async Task<int> CountUsersAsync(UserStatus status, CancellationToken ct)
        => (await _users.ListAsync(new UserListQuery(Status: status, Take: 1), ct)).Total;

    private sealed record TypeEntry(DashboardContentTypeCard Card, string SingularName, int Order, bool IsContent);
}
