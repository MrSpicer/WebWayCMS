using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// The content context: the kernel's tables and, through <see cref="ICmsModelExtension"/>s, those of every installed
/// content module and the host. One context, so a content write and everything it touches save together. It has no
/// migrations of its own: each module migrates its tables through a migrations-only context
/// (<see cref="CmsExtensionDbContext{TSelf}"/>).
/// </summary>
public class CmsDbContext : DbContext, IDataProtectionKeyContext, IExtensibleDbContext
{
    internal const string NoCurrentSiteMessage = "There is no current site: the default site has not been created yet.";

    private readonly IReadOnlyList<ICmsModelExtension> _modelExtensions;
    private readonly ISiteContext? _siteContext;

    public CmsDbContext(
        DbContextOptions<CmsDbContext> options,
        IEnumerable<ICmsModelExtension>? modelExtensions = null,
        ISiteContext? siteContext = null)
        : this((DbContextOptions)options, modelExtensions, siteContext)
    {
    }

    protected CmsDbContext(DbContextOptions options, IEnumerable<ICmsModelExtension>? modelExtensions, ISiteContext? siteContext = null)
        : base(options)
    {
        _modelExtensions = CmsModelExtensions.For<CmsDbContext>(modelExtensions);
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
    /// The site a new node belongs to for <paramref name="scope"/>: null for a tenant-scoped type, else
    /// <see cref="SiteIdForNewRow(Guid?)"/>.
    /// </summary>
    public Guid? SiteIdForNewRow(Guid? preferred, Services.ContentTypes.ContentTypeScope scope)
        => scope == Services.ContentTypes.ContentTypeScope.Tenant ? null : SiteIdForNewRow(preferred);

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

    internal IReadOnlyList<Type> ModelExtensionTypes => CmsModelExtensions.TypesOf(_modelExtensions);

    IReadOnlyList<Type> IExtensibleDbContext.ModelExtensionTypes => ModelExtensionTypes;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        new AssemblyModelExtension(typeof(CmsDbContext).Assembly).Configure(modelBuilder);
        foreach (var extension in _modelExtensions)
        {
            extension.Configure(modelBuilder);
        }

        CmsQueryFilters.ApplySite(modelBuilder, this);
    }
}
