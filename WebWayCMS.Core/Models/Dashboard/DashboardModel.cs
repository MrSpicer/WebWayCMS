using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Models.Dashboard;

/// <inheritdoc cref="IDashboardModel"/>
/// <remarks>
/// Every content type comes from <see cref="IContentTypeRegistry"/> (CMS and host types alike), named, iconed and
/// ordered by its published registration. The Content section holds exactly what the navbar's Content dropdown
/// lists (a published registration, an admin handler, not an <see cref="AdminNavigationGroups"/> Advanced type);
/// every other type, store-only ones included, goes in System.
/// </remarks>
public sealed class DashboardModel : IDashboardModel
{
    /// <summary>The icon of a type whose registration names none.</summary>
    public const string DefaultIconClass = "fas fa-cube";

    /// <summary>The icon of a Manage link to an admin surface that is not a content type.</summary>
    public const string AdminSurfaceIconClass = "fas fa-cog";

    /// <summary>How many Recent Changes rows the dashboard shows.</summary>
    public const int RecentCount = 10;

    private readonly IContentTypeRegistry _contentTypes;
    private readonly IContentTypeRegistrationService _registrations;
    private readonly IAdminHandlerRegistry _handlers;
    private readonly IContentOverviewService _overview;
    private readonly ICMSRouteService _routes;
    private readonly IUserAdminService _users;
    private readonly IMediaLibrary _media;

    public DashboardModel(
        IContentTypeRegistry contentTypes,
        IContentTypeRegistrationService registrations,
        IAdminHandlerRegistry handlers,
        IContentOverviewService overview,
        ICMSRouteService routes,
        IUserAdminService users,
        IMediaLibrary media)
    {
        _contentTypes = contentTypes ?? throw new ArgumentNullException(nameof(contentTypes));
        _registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
        _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
        _overview = overview ?? throw new ArgumentNullException(nameof(overview));
        _routes = routes ?? throw new ArgumentNullException(nameof(routes));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _media = media ?? throw new ArgumentNullException(nameof(media));
    }

    public async Task<DashboardViewModel> GetAsync(CancellationToken ct = default)
    {
        var published = await _registrations.GetPublishedByKeyAsync(ct);
        var counts = await _overview.GetCountsByTypeAsync(ct);

        var types = _contentTypes.All
            .Select(d => Describe(d, published, counts))
            .OrderBy(t => t.Order)
            .ThenBy(t => t.Card.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var content = types.Where(t => t.IsContent).ToList();
        var system = types.Where(t => !t.IsContent).ToList();

        var createLinks = content
            .Select(t => new DashboardLink("New " + t.SingularName, $"/wadmin/{t.Card.Key}/create", "fas fa-plus"))
            .ToList();
        var manageLinks = content.Concat(system)
            .Where(t => t.Card.Href != null)
            .Select(t => new DashboardLink(t.Card.Name, t.Card.Href!, t.Card.IconClass))
            .Concat(_handlers.All
                .Where(h => !h.IsContentType)
                .OrderBy(h => h.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Select(h => new DashboardLink(
                    ContentTypeDescriptor.Pluralize(h.DisplayName), "/wadmin/" + h.ContentType, AdminSurfaceIconClass)))
            .ToList();

        // The overview matches keys case-insensitively, so every row's type is one of these.
        var contentByKey = content.ToDictionary(t => t.Card.Key, StringComparer.OrdinalIgnoreCase);
        var recent = (await _overview.GetRecentlyChangedAsync(contentByKey.Keys, RecentCount, ct))
            .Select(r =>
            {
                var type = contentByKey[r.ContentTypeKey];
                return new DashboardRecentItem(
                    r.Title, type.SingularName, r.ChangeNote, r.State, r.ChangedUtc, r.IsLive,
                    $"/wadmin/{type.Card.Key}/edit/{r.NodeId}");
            })
            .ToList();

        var routeCount = (await _routes.GetActiveRoutesAsync(ct)).Count;
        var userSummary = new DashboardUserSummary(
            await CountUsersAsync(UserStatus.Active, ct),
            await CountUsersAsync(UserStatus.Unconfirmed, ct),
            await CountUsersAsync(UserStatus.Locked, ct));
        var media = await _media.GetSummaryAsync(ct);
        var images = types.FirstOrDefault(t => string.Equals(t.Card.Key, "images", StringComparison.OrdinalIgnoreCase));

        return new DashboardViewModel(
            content.Select(t => t.Card).ToList(),
            system.Select(t => t.Card).ToList(),
            recent,
            createLinks,
            manageLinks,
            routeCount,
            userSummary,
            media,
            images?.Card.Href);
    }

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
