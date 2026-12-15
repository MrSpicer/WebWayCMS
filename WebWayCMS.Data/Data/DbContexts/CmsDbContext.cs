using System.Diagnostics.CodeAnalysis;
using System.Reflection;

using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.DbContexts;

public class CmsDbContext : IdentityDbContext, IDataProtectionKeyContext
{
    internal const string NoCurrentSiteMessage = "There is no current site: the default site has not been created yet.";

    private readonly IEnumerable<ICmsModelExtension> _modelExtensions;
    private readonly ISiteContext? _siteContext;

    public CmsDbContext(
        DbContextOptions<CmsDbContext> options,
        IEnumerable<ICmsModelExtension>? modelExtensions = null,
        ISiteContext? siteContext = null)
        : base(options)
    {
        _modelExtensions = modelExtensions ?? Array.Empty<ICmsModelExtension>();
        _siteContext = siteContext;
    }

    protected CmsDbContext(DbContextOptions options, IEnumerable<ICmsModelExtension>? modelExtensions, ISiteContext? siteContext = null)
        : base(options)
    {
        _modelExtensions = modelExtensions ?? Array.Empty<ICmsModelExtension>();
        _siteContext = siteContext;
    }

    /// <summary>
    /// True when the context was given a site context (every host registers one): the <see cref="CmsQueryFilters.Site"/>
    /// filter is on. A context built without one (design time, unit tests) reads every site.
    /// </summary>
    public bool SiteFilterEnabled => _siteContext != null;

    /// <summary>The site reads are scoped to and new rows are stamped with; null with no site context or no site yet.</summary>
    public Guid? CurrentSiteId => _siteContext?.SiteId;

    /// <summary>The current site's enabled cultures (none with no site context): what a variant falls back through.</summary>
    public IReadOnlyList<Services.Sites.SiteCultureInfo> SiteCultures => _siteContext?.Cultures ?? [];

    /// <summary>
    /// The site a new node or route row belongs to: <paramref name="preferred"/> when one is given, else the current
    /// site. Throws when the context has a site context but no site exists yet; without a site context (unit tests)
    /// it is <see cref="Guid.Empty"/>.
    /// </summary>
    public Guid SiteIdForNewRow(Guid? preferred = null)
    {
        if (preferred is { } site && site != Guid.Empty)
            return site;
        if (!SiteFilterEnabled)
            return Guid.Empty;
        return CurrentSiteId ?? throw new InvalidOperationException(NoCurrentSiteMessage);
    }

    /// <summary>
    /// True while a database transaction is open on this context. Published-mode reads skip the content
    /// read cache then: they may see the transaction's uncommitted writes (which a rollback would leave
    /// cached) and must see them (a cached pre-transaction value would hide them from the writer).
    /// Virtual because the InMemory provider never reports a transaction; tests override it.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public virtual bool HasOpenTransaction => Database.CurrentTransaction is not null;

    /// <summary>
    /// The ASP.NET Core Data Protection key ring. Every host on the database (admin and rendering-only) reads
    /// and writes the same keys, so auth cookies, antiforgery tokens and emailed account tokens (invitation,
    /// password reset, email confirmation) survive a redeploy and are valid on every host.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    internal IReadOnlyList<Type> ModelExtensionTypes => _modelExtensions.Select(e => e.GetType()).ToArray();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        foreach (var extension in _modelExtensions)
        {
            extension.Configure(modelBuilder);
        }

        CmsQueryFilters.ApplySite(modelBuilder, this);
    }
}
