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

namespace WebWayCMS.Host.Tests;

/// <summary>Every module's context with migrations: its snapshot is current, and each table has exactly one owner.</summary>
[TestFixture]
public class MigrationContextTests
{
    /// <summary>Every package of the metapackage.</summary>
    private static readonly Assembly[] Packages = Directory.GetFiles(AppContext.BaseDirectory, "WebWayCMS*.dll")
        .Select(Path.GetFileNameWithoutExtension)
        .Where(name => !name!.EndsWith(".Tests", StringComparison.Ordinal))
        .Select(name => Assembly.Load(name!))
        .ToArray();

    /// <summary>The whole model of <typeparamref name="T"/>, as a host with every module builds it.</summary>
    private static ICmsModelExtension[] EveryModule<T>()
        => Packages.Where(a => a != typeof(CmsDbContext).Assembly).SelectMany(AssemblyModelExtension.ForEveryContext).Where(e => e.ContextType == typeof(T)).ToArray<ICmsModelExtension>();

    private static CmsDbContext Content() => new(new DbContextOptionsBuilder<CmsDbContext>().UseNpgsql("Host=unused").Options, EveryModule<CmsDbContext>());

    /// <summary>The contexts as <c>dotnet ef</c> builds them, found like it finds them.</summary>
    private static IEnumerable<TestCaseData> Contexts()
    {
        foreach (var factory in Packages.SelectMany(a => a.GetTypes()))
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
        using var content = Content();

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
        using var withTokens = new AccountsDbContext(
            new DbContextOptionsBuilder<AccountsDbContext>().UseNpgsql("Host=unused").ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>().Options, EveryModule<AccountsDbContext>());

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
        using var content = Content();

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
        using var content = Content();
        var targets = new[] { typeof(PageSetSnapshot), typeof(PageSetSnapshotItem) }
            .SelectMany(t => content.Model.FindEntityType(t)!.GetForeignKeys())
            .Select(k => k.PrincipalEntityType.ClrType);

        Assert.That(targets, Is.EqualTo(new[] { typeof(PageSetSnapshot) }));
    }
}
