using Microsoft.EntityFrameworkCore;

namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// A contributed piece of an EF Core model. Implementations are injected into the context they name and applied, in
/// registration order, after its own entity configurations. This is the seam a module or host uses to add its
/// EF-backed types without editing CMS source.
/// </summary>
public interface ICmsModelExtension
{
    /// <summary>The context whose model this extends: <see cref="CmsDbContext"/> (content) unless it says otherwise.</summary>
    Type ContextType => typeof(CmsDbContext);

    void Configure(ModelBuilder modelBuilder);
}
