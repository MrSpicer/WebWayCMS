using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.EntityConfiguration;

public sealed class PageLayoutDTOEntityConfiguration : IEntityTypeConfiguration<PageLayoutDTO>
{
    public void Configure(EntityTypeBuilder<PageLayoutDTO> entity)
    {
        entity.ConfigureContentLink();
        entity.Property(e => e.ViewName).IsRequired().HasMaxLength(PageLayoutDTO.ViewNameMaxLength);
        entity.ToTable("PageLayouts");
    }
}
