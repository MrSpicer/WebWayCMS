using System.Reflection;

using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.DesignTime;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Tests;

/// <summary>Every context with migrations: its snapshot is current, and each table has exactly one owner.</summary>
[TestFixture]
public class MigrationContextTests
{
    /// <summary>The contexts as <c>dotnet ef</c> builds them, found like it finds them.</summary>
    private static IEnumerable<TestCaseData> Contexts()
    {
        foreach (var factory in typeof(CmsDbContext).Assembly.GetTypes())
        {
            var contract = factory.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDesignTimeDbContextFactory<>));
            if (contract != null)
                yield return new TestCaseData(factory).SetArgDisplayNames(contract.GetGenericArguments()[0].Name);
        }
    }

    private static DbContext Create(Type factory)
        => (DbContext)factory.GetMethod("CreateDbContext")!.Invoke(Activator.CreateInstance(factory), [Array.Empty<string>()])!;

    private static IEnumerable<string> OwnTables(DbContext context)
        => context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .Where(t => !t.IsTableExcludedFromMigrations())
            .Select(t => t.GetTableName()!)
            .Distinct();

    [TestCaseSource(nameof(Contexts))]
    public void Migrations_MatchTheModel(Type factory)
    {
        using var context = Create(factory);

        Assert.Multiple(() =>
        {
            Assert.That(context.Database.GetMigrations(), Is.Not.Empty);
            Assert.That(context.Database.HasPendingModelChanges(), Is.False, "add a migration for this context");
        });
    }

    [Test]
    public void EveryTable_IsMigratedByExactlyOneContext()
    {
        var owned = new List<string>();
        foreach (var factory in Contexts().Select(c => (Type)c.Arguments[0]!))
        {
            using var context = Create(factory);
            owned.AddRange(OwnTables(context));
        }
        // The kernel's context sees the whole content model, the tables it does not migrate included.
        using var content = new KernelMigrationsDbContextFactory().CreateDbContext([]);

        Assert.Multiple(() =>
        {
            Assert.That(owned, Is.Unique);
            Assert.That(content.Model.GetEntityTypes().Select(t => t.GetTableName()).Except(owned), Is.Empty, "content tables nobody migrates");
        });
    }

    [Test]
    public void HistoryTables_AreAllDifferent()
    {
        var names = Contexts()
            .Select(c => ((Type)c.Arguments[0]!).GetMethod("CreateDbContext")!.ReturnType.GetField("HistoryTable")!.GetRawConstantValue())
            .ToList();

        Assert.That(names, Is.Unique.And.No.Member("__EFMigrationsHistory"));
    }

    [Test]
    public void Accounts_HasTheIdentityTablesAndProfiles_AndTokensOnlyWhenContributed()
    {
        using var alone = new AccountsDbContextFactory().CreateDbContext([]);
        using var withTokens = TestContexts.Accounts(TestContexts.NewDb());

        Assert.Multiple(() =>
        {
            Assert.That(OwnTables(alone), Does.Contain("AspNetUsers").And.Contain("AspNetUserPasskeys").And.Contain("UserProfiles"));
            Assert.That(alone.Model.FindEntityType(typeof(ApiTokenDTO)), Is.Null);
            Assert.That(withTokens.Model.FindEntityType(typeof(ApiTokenDTO)), Is.Not.Null);
            Assert.That(alone.Model.FindEntityType(typeof(ContentNode)), Is.Null);
        });
    }

    [Test]
    public void Content_HasNoAccountOrLogTables_ButTheKeyRing()
    {
        using var content = TestContexts.Cms(TestContexts.NewDb());

        Assert.Multiple(() =>
        {
            foreach (var type in new[] { typeof(IdentityUser), typeof(UserProfileDTO), typeof(ApiTokenDTO), typeof(LogEntryDTO) })
                Assert.That(content.Model.FindEntityType(type), Is.Null, type.Name);
            Assert.That(content.Model.FindEntityType(typeof(DataProtectionKey)), Is.Not.Null);
        });
    }

    [Test]
    public void PageHistory_HasNoForeignKeyToContent_SoItsRowsNeverBlockADelete()
    {
        using var content = TestContexts.Cms(TestContexts.NewDb());
        var targets = new[] { typeof(PageSetSnapshot), typeof(PageSetSnapshotItem) }
            .SelectMany(t => content.Model.FindEntityType(t)!.GetForeignKeys())
            .Select(k => k.PrincipalEntityType.ClrType);

        Assert.That(targets, Is.EqualTo(new[] { typeof(PageSetSnapshot) }));
    }

    [Test]
    public void AccountsExtension_OwnsItsOwnAssemblysTypesByDefault()
    {
        using var context = new AccountsProbeContext(DesignTimeOptions.For<AccountsProbeContext>("h"),
            [new AssemblyModelExtension(typeof(AccountsProbeContext).Assembly, typeof(AccountsDbContext))]);

        Assert.That(OwnTables(context), Is.EqualTo(new[] { "AccountProbes" }));
    }

    [Test]
    public void ForEveryContext_NamesTheContextsTheConfigurationsBelongTo()
    {
        var contexts = AssemblyModelExtension.ForEveryContext(Assembly.GetExecutingAssembly()).Select(e => e.ContextType);

        Assert.Multiple(() =>
        {
            Assert.That(contexts, Is.EquivalentTo(new[] { typeof(CmsDbContext), typeof(AccountsDbContext) }));
            Assert.That(AssemblyModelExtension.ForEveryContext(typeof(object).Assembly), Is.Empty);
            Assert.That(() => AssemblyModelExtension.ForEveryContext(null!).ToList(), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void NullArguments_Throw() => Assert.Multiple(() =>
    {
        Assert.That(() => new CmsEntityContextAttribute(null!), Throws.ArgumentNullException);
        Assert.That(() => ContentModelConfiguration.MigrateOnly(null!, _ => true), Throws.ArgumentNullException);
        Assert.That(() => new ModelBuilder().MigrateOnly(null!), Throws.ArgumentNullException);
    });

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
