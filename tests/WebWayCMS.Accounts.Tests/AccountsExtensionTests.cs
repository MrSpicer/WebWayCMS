using System.Reflection;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.DesignTime;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class AccountsExtensionTests
{
    private static IEnumerable<string> OwnTables(DbContext context)
        => context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .Where(t => !t.IsTableExcludedFromMigrations())
            .Select(t => t.GetTableName()!)
            .Distinct();

    [Test]
    public void AccountsDbContext_HasTheUsers()
    {
        using var accounts = TestContexts.Accounts(TestContexts.NewDb());

        Assert.That(accounts.Users, Is.Not.Null);
    }

    [Test]
    public void AccountsExtension_OwnsItsOwnAssemblysTypesByDefault()
    {
        using var context = new AccountsProbeContext(DesignTimeOptions.For<AccountsProbeContext>("h"),
            [new AssemblyModelExtension(typeof(AccountsProbeContext).Assembly, typeof(AccountsDbContext))]);

        Assert.That(OwnTables(context), Is.EquivalentTo(new[] { "AccountProbes", "ApiTokens" }), "ApiTokens is a sample linked into this assembly");
    }

    private sealed class AccountsProbeContext(DbContextOptions<AccountsProbeContext> options, IEnumerable<ICmsModelExtension> extensions)
        : AccountsExtensionDbContext<AccountsProbeContext>(options, extensions);

    private sealed class AccountProbe
    {
        public int Id { get; set; }
    }

    [CmsEntityContext(typeof(AccountsDbContext))]
    private sealed class AccountProbeConfiguration : IEntityTypeConfiguration<AccountProbe>
    {
        public void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<AccountProbe> entity) => entity.ToTable("AccountProbes");
    }
}
