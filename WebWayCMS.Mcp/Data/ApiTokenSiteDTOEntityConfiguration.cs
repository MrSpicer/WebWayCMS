using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

[CmsEntityContext(typeof(AccountsDbContext))]
public sealed class ApiTokenSiteDTOEntityConfiguration : IEntityTypeConfiguration<ApiTokenSiteDTO>
{
    public void Configure(EntityTypeBuilder<ApiTokenSiteDTO> entity)
    {
        entity.HasKey(e => new { e.TokenId, e.SiteId });
        entity.HasOne<ApiTokenDTO>()
              .WithMany()
              .HasForeignKey(e => e.TokenId)
              .OnDelete(DeleteBehavior.Cascade);
        entity.ToTable("ApiTokenSites");
    }
}
