using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.EntityConfiguration;

namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// The account tables: ASP.NET Identity's and the user profiles, plus what modules hang off a user (extensions whose
/// <see cref="ICmsModelExtension.ContextType"/> is this context). Separate from the content context, so a host
/// without accounts has none of them. Content refers to users by id only, with no foreign key.
/// </summary>
public class AccountsDbContext : IdentityDbContext, IExtensibleDbContext, ICatalogDbContext
{
    public const string HistoryTable = "__EFMigrationsHistory_Accounts";

    private readonly IReadOnlyList<ICmsModelExtension> _modelExtensions;

    public AccountsDbContext(DbContextOptions<AccountsDbContext> options, IEnumerable<ICmsModelExtension>? modelExtensions = null)
        : this((DbContextOptions)options, modelExtensions)
    {
    }

    protected AccountsDbContext(DbContextOptions options, IEnumerable<ICmsModelExtension>? modelExtensions)
        : base(options)
    {
        _modelExtensions = CmsModelExtensions.For<AccountsDbContext>(modelExtensions);
    }

    IReadOnlyList<Type> IExtensibleDbContext.ModelExtensionTypes => CmsModelExtensions.TypesOf(_modelExtensions);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new UserProfileDTOEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SiteGrantDTOEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PendingErasureDTOEntityConfiguration());
        foreach (var extension in _modelExtensions)
            extension.Configure(modelBuilder);
    }
}
