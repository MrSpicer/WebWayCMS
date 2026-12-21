using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;

namespace WebWayCMS.Data.Tests.Permissions;

/// <summary>Each declared default is stored once; one an admin deleted never comes back.</summary>
[TestFixture]
public class PermissionDefaultsSeederTests
{
    private string _db = null!;
    private IPermissionRuleService _rules = null!;
    private List<PermissionRuleDTO> _added = null!;

    private static readonly PermissionDefaultRule[] Defaults =
    [
        new("Admin", ContentPermissions.All),
        new("Editor", ContentPermissions.Delete, PermissionEffect.Deny, PermissionTargetKind.ContentType, "pages"),
        new("editor ", "content.DELETE", PermissionEffect.Deny, PermissionTargetKind.ContentType, "PAGES"),
    ];

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _added = [];
        _rules = Substitute.For<IPermissionRuleService>();
        _rules.AddAsync(Arg.Any<PermissionRuleDTO>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            _added.Add(call.Arg<PermissionRuleDTO>());
            await _catalog!.SaveChangesAsync();
            return (true, (string?)null);
        });
    }

    private CatalogDbContext? _catalog;

    private PermissionDefaultsSeeder Seeder(IEnumerable<PermissionDefaultRule>? defaults = null)
    {
        _catalog = Catalog();
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero));
        return new PermissionDefaultsSeeder(_catalog, _rules, defaults ?? Defaults, clock);
    }

    private CatalogDbContext Catalog() => new(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(_db).Options);

    [Test]
    public async Task ApplyAsync_StoresEachDefaultOnce_AsASystemRule()
    {
        Assert.That(await Seeder().ApplyAsync(), Is.EqualTo(2));
        Assert.That(await Seeder().ApplyAsync(), Is.Zero);

        await using var catalog = Catalog();
        Assert.Multiple(async () =>
        {
            Assert.That(_added.Select(r => (r.RoleName, r.Permission, r.Effect, r.Scope, r.TargetKind, r.TargetKey)), Is.EqualTo(new[]
            {
                ("Admin", ContentPermissions.All, PermissionEffect.Allow, PermissionRuleScope.System, PermissionTargetKind.Everything, (string?)null),
                ("Editor", ContentPermissions.Delete, PermissionEffect.Deny, PermissionRuleScope.System, PermissionTargetKind.ContentType, "pages"),
            }));
            Assert.That(await catalog.PermissionDefaultsApplied.Select(a => a.Key).ToListAsync(),
                Is.EquivalentTo(new[] { "admin|*|allow|everything|", "editor|content.delete|deny|contenttype|pages" }));
            Assert.That((await catalog.PermissionDefaultsApplied.FirstAsync()).AppliedUtc, Is.EqualTo(new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc)));
        });
    }

    [Test]
    public async Task ApplyAsync_ARuleThatCannotBeStored_StopsTheBoot_WithoutALedgerRow()
    {
        _rules.AddAsync(Arg.Any<PermissionRuleDTO>(), Arg.Any<CancellationToken>()).Returns((false, "bad"));
        var seeder = Seeder([new PermissionDefaultRule("Editor", "x.y")]);

        Assert.That(() => seeder.ApplyAsync(), Throws.InvalidOperationException.With.Message.Contains("bad"));
        Assert.That(_catalog!.ChangeTracker.Entries<PermissionDefaultAppliedDTO>(), Is.Empty);
    }

    [Test]
    public async Task RunAsync_AppliesTheSeederOfTheScope()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Seeder());
        await using var provider = services.BuildServiceProvider();

        await PermissionDefaultsSeeder.RunAsync(provider, CancellationToken.None);

        Assert.That(_added, Has.Count.EqualTo(2));
        await using var withoutDatabase = new ServiceCollection().BuildServiceProvider();
        Assert.That(() => PermissionDefaultsSeeder.RunAsync(withoutDatabase, CancellationToken.None), Throws.Nothing);
        Assert.That(() => PermissionDefaultsSeeder.RunAsync(null!, CancellationToken.None), Throws.ArgumentNullException);
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        var catalog = Catalog();
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionDefaultsSeeder(null!, _rules, []), Throws.ArgumentNullException);
            Assert.That(() => new PermissionDefaultsSeeder(catalog, null!, []), Throws.ArgumentNullException);
            Assert.That(() => new PermissionDefaultsSeeder(catalog, _rules, null!), Throws.ArgumentNullException);
            Assert.That(new PermissionDefaultsSeeder(catalog, _rules, []), Is.Not.Null);
        });
    }
}
