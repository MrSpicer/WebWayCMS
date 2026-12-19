using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore.Design;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Data.DesignTime;

[ExcludeFromCodeCoverage]
public sealed class EditingAwarenessMigrationsDbContextFactory : IDesignTimeDbContextFactory<EditingAwarenessMigrationsDbContext>
{
    public EditingAwarenessMigrationsDbContext CreateDbContext(string[] args)
        => new(DesignTimeOptions.For<EditingAwarenessMigrationsDbContext>(EditingAwarenessMigrationsDbContext.HistoryTable),
            [new AssemblyModelExtension(typeof(EditingAwarenessMigrationsDbContext).Assembly)]);
}
