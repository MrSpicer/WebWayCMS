using System.Text.Json;

using Microsoft.EntityFrameworkCore;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Accounts.Tests.Permissions;

/// <summary>The seed's <c>permissions</c> blocks: rules applied like seed items, roles created, items resolved through the ledger.</summary>
[TestFixture]
public class PermissionSeedBlockHandlerTests
{
    private static readonly Guid Site = Guid.Parse("5eed0000-0000-4000-8000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("5eed0000-0000-4000-8000-000000000002");
    private static readonly Guid SeededPage = Guid.Parse("5eed0000-0000-4000-8000-000000000003");
    private static readonly Guid PageNode = Guid.Parse("5eed0000-0000-4000-8000-000000000004");
    private static readonly Guid SeededRule = Guid.Parse("5eed0000-0000-4000-8000-000000000005");
    private static readonly Guid Node = Guid.Parse("5eed0000-0000-4000-8000-000000000006");

    private FakePermissionRuleService _rules = null!;
    private CatalogDbContext _catalog = null!;
    private Dictionary<Guid, ContentSeedRecordDTO> _ledger = null!;
    private IContentSeedRecordService _records = null!;
    private IUserAdminService _users = null!;
    private ISiteContext _site = null!;
    private ITenantContext _tenant = null!;

    [SetUp]
    public void SetUp()
    {
        _rules = new FakePermissionRuleService();
        _catalog = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _ledger = new Dictionary<Guid, ContentSeedRecordDTO>
        {
            [SeededPage] = new() { SeedId = SeededPage, ContentTypeKey = "pages", NodeId = PageNode },
            [SeededRule] = new() { SeedId = SeededRule, ContentTypeKey = PermissionSeedBlockHandler.LedgerKey, NodeId = Guid.Empty },
        };
        _records = Substitute.For<IContentSeedRecordService>();
        _records.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c => _ledger.GetValueOrDefault(c.Arg<Guid>()));
        _records.GetAnyAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(c => _ledger.GetValueOrDefault(c.Arg<Guid>()));
        _records.When(r => r.UpsertAsync(Arg.Any<ContentSeedRecordDTO>(), Arg.Any<CancellationToken>()))
            .Do(c => _ledger[c.Arg<ContentSeedRecordDTO>().SeedId] = c.Arg<ContentSeedRecordDTO>());
        _users = Substitute.For<IUserAdminService>();
        var roles = new List<RoleSummary> { new("Editor", 0, true) };
        _users.ListRolesAsync(Arg.Any<CancellationToken>()).Returns(_ => (IReadOnlyList<RoleSummary>)roles.ToList());
        _users.CreateRoleAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c =>
        {
            roles.Add(new RoleSummary(c.ArgAt<string>(0), 0, false));
            return UserAdminResult.Ok();
        });
        _users.CreateRoleAsync("Bad name", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(UserAdminResult.Fail("no"));
        _site = Substitute.For<ISiteContext>();
        _site.SiteId.Returns(Site);
        _tenant = Substitute.For<ITenantContext>();
        _tenant.TenantId.Returns(Tenant);
    }

    [TearDown]
    public void TearDown() => _catalog.Dispose();

    private PermissionSeedBlockHandler Handler(bool withContexts = true)
        => withContexts ? new(_rules, _catalog, _records, _users, _site, _tenant) : new(_rules, _catalog, _records, _users);

    private static ContentSeedBlock Block(string json, string source = "p.json")
        => new(new ContentSeedSource(source, json), JsonDocument.Parse(json).RootElement);

    private static string Rule(Guid id, string more) => $$"""{ "id": "{{id}}", {{more}} }""";

    [Test]
    public async Task ApplyAsync_AddsEachRule_InItsScope_AndRecordsIt()
    {
        Guid site = Guid.NewGuid(), tenant = Guid.NewGuid(), global = Guid.NewGuid(), item = Guid.NewGuid(), seeded = Guid.NewGuid();

        await Handler().ApplyAsync(
        [
            Block($"[{Rule(site, "\"role\": \"editor\", \"permission\": \"content.publish\", \"effect\": \"deny\", \"target\": \"contentType\", \"targetKey\": \" faqs \"")}," +
                $"{Rule(tenant, "\"role\": \"everyone\", \"permission\": \"content.view\", \"effect\": \"Allow\", \"scope\": \"tenant\"")}]"),
            Block($"[{Rule(global, "\"role\": \"signed-in users\", \"permission\": \"content.view\", \"effect\": \"allow\", \"scope\": \"global\", \"culture\": \" fr \", \"segment\": \" \", \"versionState\": \"Published\", \"ownContentOnly\": true")}," +
                $"{Rule(item, $"\"role\": \"Reviewers\", \"permission\": \"content.edit\", \"effect\": \"allow\", \"item\": \"{Node}\", \"coverage\": \"item\", \"scope\": \"global\"")}," +
                $"{Rule(seeded, $"\"role\": \"Reviewers\", \"permission\": \"content.view\", \"effect\": \"deny\", \"item\": \"@seed:{SeededPage}\", \"targetKey\": \"x\"")}]"),
        ]);

        var rules = _rules.Rules;
        Assert.Multiple(() =>
        {
            Assert.That(rules, Has.Count.EqualTo(5));
            Assert.That(rules[0], Is.EqualTo(rules[0] with
            {
                RoleName = "Editor", Permission = ContentPermissions.Publish, Effect = PermissionEffect.Deny, Scope = PermissionRuleScope.Site,
                ScopeId = Site, TargetKind = PermissionTargetKind.ContentType, TargetKey = "faqs",
            }));
            Assert.That(rules[0].Id, Is.Not.EqualTo(site), "a site rule's id is the seed's for this site");
            Assert.That((rules[1].RoleName, rules[1].Scope, rules[1].ScopeId), Is.EqualTo((PermissionHolders.Everyone, PermissionRuleScope.Tenant, (Guid?)Tenant)));
            Assert.That(rules[2], Is.EqualTo(rules[2] with
            {
                Id = global, RoleName = PermissionHolders.SignedIn, Scope = PermissionRuleScope.System, ScopeId = null,
                Culture = "fr", Segment = null, VersionState = ContentVersionState.Published, OwnContentOnly = true,
            }));
            Assert.That((rules[3].NodeId, rules[3].TargetKind, rules[3].Coverage, rules[3].Scope, rules[3].ScopeId),
                Is.EqualTo(((Guid?)Node, PermissionTargetKind.Item, PermissionItemCoverage.Item, PermissionRuleScope.Site, (Guid?)Site)),
                "an item rule is always a site rule");
            Assert.That((rules[4].NodeId, rules[4].TargetKey), Is.EqualTo(((Guid?)PageNode, (string?)null)));
            Assert.That(_ledger[item].NodeId, Is.EqualTo(Node));
            Assert.That(_ledger[site].NodeId, Is.EqualTo(Guid.Empty));
            Assert.That(_ledger[site].ContentTypeKey, Is.EqualTo(PermissionSeedBlockHandler.LedgerKey));
            Assert.That(_ledger[site].Source, Is.EqualTo("p.json"));
            Assert.That(Handler().Block, Is.EqualTo("permissions"));
        });
        await _users.Received(1).CreateRoleAsync("Reviewers", Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ApplyAsync_AnUnchangedRule_IsLeftAsTheAdminLeftIt_AChangedOneReplacesIt()
    {
        var id = Guid.NewGuid();
        var json = $"[{Rule(id, "\"role\": \"Editor\", \"permission\": \"content.delete\", \"effect\": \"allow\"")}]";
        await Handler().ApplyAsync([Block(json)]);
        var first = _rules.Rules.Single();
        _rules.Rules.Clear();

        await Handler().ApplyAsync([Block(json.Replace("\"role\"", "  \"role\""))]);
        var afterSame = _rules.Rules.Count;
        _rules.Rules.Add(first with { Effect = PermissionEffect.Deny });
        await Handler().ApplyAsync([Block(json.Replace("allow", "deny").Replace("content.delete", "content.publish"))]);

        Assert.Multiple(() =>
        {
            Assert.That(afterSame, Is.Zero, "the admin's removal stays: whitespace is no change");
            Assert.That(_rules.Rules.Single().Id, Is.EqualTo(first.Id), "the same rule, replaced");
            Assert.That(_rules.Rules.Single().Permission, Is.EqualTo(ContentPermissions.Publish));
        });
    }

    [Test]
    public async Task ApplyAsync_AGlobalOrTenantRule_IsAppliedOnce_ForEverySite()
    {
        Guid site = Guid.NewGuid(), tenant = Guid.NewGuid(), global = Guid.NewGuid();
        var json = $"[{Rule(site, "\"role\": \"Editor\", \"permission\": \"content.view\", \"effect\": \"allow\"")}," +
            $"{Rule(tenant, "\"role\": \"Editor\", \"permission\": \"content.edit\", \"effect\": \"allow\", \"scope\": \"tenant\"")}," +
            $"{Rule(global, "\"role\": \"Editor\", \"permission\": \"content.delete\", \"effect\": \"allow\", \"scope\": \"global\"")}]";
        await Handler().ApplyAsync([Block(json)]);
        var keys = _catalog.Set<PermissionDefaultAppliedDTO>().Select(a => a.Key).ToList();
        // The admin removes the global rule; then a second site of the tenant is seeded (its own ledger is empty).
        _rules.Rules.RemoveAll(r => r.Id == global);
        _ledger.Clear();
        _site.SiteId.Returns(Guid.NewGuid());
        await Handler().ApplyAsync([Block(json)]);

        Assert.Multiple(() =>
        {
            Assert.That(keys, Has.Count.EqualTo(2));
            Assert.That(keys, Has.All.StartWith("seed:"));
            Assert.That(keys, Has.Some.StartWith($"seed:{global}:"));
            Assert.That(_ledger.Keys, Is.EquivalentTo(new[] { site }), "only the site rule is in the site's ledger");
            Assert.That(_rules.Rules.Count(r => r.Permission == ContentPermissions.View), Is.EqualTo(2), "one site rule per site");
            Assert.That(_rules.Rules.Count(r => r.Permission == ContentPermissions.Edit), Is.EqualTo(1), "one tenant rule");
            Assert.That(_rules.Rules.Any(r => r.Id == global), Is.False, "the admin's removal stays");
        });
    }

    [Test]
    public async Task ApplyAsync_SkipsWhatCanNotBeApplied_AndRecordsNothingForIt()
    {
        var ids = Enumerable.Range(0, 9).Select(_ => Guid.NewGuid()).ToArray();
        _rules.Rules.Add(new PermissionRuleDTO());

        await Handler().ApplyAsync(
        [
            Block("""{ "role": "Editor" }"""),
            Block($$"""[ { "role": "Editor" }, { "id": "{{ids[0]}}", "effect": "maybe" }, 7 ]"""),
            Block($"[{Rule(ids[1], $"\"role\": \"Editor\", \"permission\": \"content.view\", \"item\": \"@seed:{Guid.NewGuid()}\"")}," +
                $"{Rule(ids[2], "\"role\": \"Editor\", \"permission\": \"content.view\", \"item\": \"@seed:nope\"")}," +
                $"{Rule(ids[3], $"\"role\": \"Editor\", \"permission\": \"content.view\", \"item\": \"@seed:{SeededRule}\"")}," +
                $"{Rule(ids[4], "\"role\": \"Editor\", \"permission\": \"content.view\", \"item\": \"not-a-guid\"")}," +
                $"{Rule(ids[5], "\"role\": \"Editor\", \"permission\": \"content.view\", \"scope\": \"planet\"")}," +
                $"{Rule(ids[6], "\"role\": \"Bad name\", \"permission\": \"content.view\"")}," +
                $"{Rule(ids[7], "\"role\": \"Editor\", \"permission\": \"content.view\", \"target\": \"field\", \"targetKey\": \"nofield\"")}]"),
        ]);
        _rules.FailAdds = "no";
        await Handler().ApplyAsync([Block($"[{Rule(ids[8], "\"role\": \"Editor\", \"permission\": \"content.view\"")}]")]);

        Assert.Multiple(() =>
        {
            Assert.That(_rules.Rules, Has.Count.EqualTo(1), "only the rule that was there");
            Assert.That(ids.Where(_ledger.ContainsKey), Is.Empty);
            Assert.That(_catalog.Set<PermissionDefaultAppliedDTO>().Count(), Is.Zero);
        });
    }

    [Test]
    public async Task ApplyAsync_ASiteRule_WithoutASite_IsNotValid()
    {
        var id = Guid.NewGuid();
        var json = $"[{Rule(id, "\"role\": \"Editor\", \"permission\": \"content.view\"")}]";
        await Handler(withContexts: false).ApplyAsync([Block(json)]);
        _site.SiteId.Throws(new InvalidOperationException("no site"));
        await Handler().ApplyAsync([Block(json)]);

        Assert.Multiple(() =>
        {
            Assert.That(_rules.Rules, Is.Empty);
            Assert.That(() => Handler().ApplyAsync(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new PermissionSeedBlockHandler(null!, _catalog, _records, _users), Throws.ArgumentNullException);
            Assert.That(() => new PermissionSeedBlockHandler(_rules, null!, _records, _users), Throws.ArgumentNullException);
            Assert.That(() => new PermissionSeedBlockHandler(_rules, _catalog, null!, _users), Throws.ArgumentNullException);
            Assert.That(() => new PermissionSeedBlockHandler(_rules, _catalog, _records, null!), Throws.ArgumentNullException);
        });
    }
}
