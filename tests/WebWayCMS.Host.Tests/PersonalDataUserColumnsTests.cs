using System.Reflection;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Host.Tests;

/// <summary>
/// Every content, account or module column that names a user has an owner in the personal data contributors. A new user
/// column (CreatedBy, PublishedBy, DeletedBy, InvitedBy or UserId) fails this test until it is added to the map.
/// </summary>
[TestFixture]
public class PersonalDataUserColumnsTests
{
    private static readonly HashSet<string> UserColumnNames =
    [
        "CreatedBy", "PublishedBy", "DeletedBy", "InvitedBy", "UserId",
    ];

    private static readonly Dictionary<string, string> Covered = new()
    {
        ["ContentNode.CreatedBy"] = "Content",
        ["ContentVersion.CreatedBy"] = "Content",
        ["ContentVersion.PublishedBy"] = "Content",
        ["ChangeSet.CreatedBy"] = "Content",
        ["PageSetSnapshot.CreatedBy"] = "Content",
        ["RecycleBinEntryDTO.DeletedBy"] = "Content",
        ["ContentActivityDTO.UserId"] = "EditingAwareness",
        ["EditorPresenceDTO.UserId"] = "EditingAwareness",
        ["UserProfileDTO.UserId"] = "Accounts",
        ["UserProfileDTO.DeletedBy"] = "Accounts",
        ["UserProfileDTO.InvitedBy"] = "Accounts",
        ["SiteGrantDTO.UserId"] = "Accounts",
        ["ApiTokenDTO.UserId"] = "Mcp",
        ["PendingErasureDTO.UserId"] = "Accounts",
    };

    private static readonly Assembly[] Packages = Directory.GetFiles(AppContext.BaseDirectory, "WebWayCMS*.dll")
        .Select(Path.GetFileNameWithoutExtension)
        .Where(name => !name!.EndsWith(".Tests", StringComparison.Ordinal))
        .Select(name => Assembly.Load(name!))
        .ToArray();

    private static ICmsModelExtension[] EveryModule<T>()
        => Packages.Where(a => a != typeof(CmsDbContext).Assembly)
            .SelectMany(AssemblyModelExtension.ForEveryContext)
            .Where(e => e.ContextType == typeof(T))
            .ToArray<ICmsModelExtension>();

    private sealed class UniqueModelCacheKeyFactory : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => new object();
    }

    [Test]
    public void EveryUserColumn_HasAPersonalDataContributor()
    {
        using var content = new CmsDbContext(
            new DbContextOptionsBuilder<CmsDbContext>().UseNpgsql("Host=unused")
                .ReplaceService<IModelCacheKeyFactory, UniqueModelCacheKeyFactory>().Options,
            EveryModule<CmsDbContext>());
        using var accounts = new AccountsDbContext(
            new DbContextOptionsBuilder<AccountsDbContext>().UseNpgsql("Host=unused")
                .ReplaceService<IModelCacheKeyFactory, UniqueModelCacheKeyFactory>().Options,
            EveryModule<AccountsDbContext>());

        var found = new DbContext[] { content, accounts }
            .SelectMany(context => context.Model.GetEntityTypes())
            .Where(t => t.ClrType.Namespace?.StartsWith("Microsoft.AspNetCore.Identity", StringComparison.Ordinal) != true)
            .SelectMany(t => t.GetProperties()
                .Where(p => UserColumnNames.Contains(p.Name))
                .Select(p => $"{t.ClrType.Name}.{p.Name}"))
            .Distinct()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.EquivalentTo(Covered.Keys), "add the user column to the personal data contributor map");
            Assert.That(Covered.Values.Distinct(), Is.EquivalentTo(new[] { "Accounts", "Content", "EditingAwareness", "Mcp" }));
        });
    }
}
