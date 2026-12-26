using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Kernel.Tests.PersonalData;

[TestFixture]
public class ContentPersonalDataContributorTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid OtherUserId = Guid.NewGuid();
    private static readonly Guid TenantId = Guid.NewGuid();

    private ServiceProvider _provider = null!;
    private IServiceScope _scope = null!;
    private CmsDbContext _context = null!;
    private ContentPersonalDataContributor _contributor = null!;

    [SetUp]
    public void SetUp()
    {
        var services = new ServiceCollection();
        services.AddDbContext<CmsDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<CmsDbContext>();
        var tenants = Substitute.For<ITenantContext>();
        tenants.TenantId.Returns(TenantId);
        _contributor = new ContentPersonalDataContributor(_context, tenants);
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static ContentVersion Version(
        ContentNode node, int number, Guid? createdBy, Guid? publishedBy = null, ContentVersionState state = ContentVersionState.Draft,
        DateTime? createdUtc = null, DateTime? publishedUtc = null, DateTime? start = null, DateTime? end = null, bool current = true)
        => new()
        {
            Id = Guid.NewGuid(),
            NodeId = node.Id,
            Node = node,
            VersionNumber = number,
            State = state,
            IsCurrentDraft = current,
            Title = $"Title {number}",
            CreatedBy = createdBy,
            CreatedUtc = createdUtc ?? new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            PublishedBy = publishedBy,
            PublishedUtc = publishedUtc,
            PublishStartUtc = start,
            PublishEndUtc = end,
            ChangeSetId = Guid.NewGuid(),
        };

    private ContentNode Node(Guid? createdBy = null)
    {
        var node = new ContentNode
        {
            Id = Guid.NewGuid(),
            ContentTypeKey = "pages",
            CreatedBy = createdBy,
            CreatedUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        _context.Set<ContentNode>().Add(node);
        return node;
    }

    [Test]
    public void Constructor_NullContext_Throws()
    {
        Assert.That(() => new ContentPersonalDataContributor(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Properties_AreContentAndTenant()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_contributor.SectionName, Is.EqualTo("Content"));
            Assert.That(_contributor.Store, Is.EqualTo(PersonalDataStore.Tenant));
        });
    }

    [Test]
    public async Task Export_WithInvalidId_ReturnsNull()
    {
        Assert.That(await _contributor.ExportAsync("not-a-guid"), Is.Null);
    }

    [Test]
    public async Task Export_ReturnsItemsCreatedAndVersionsCreatedOrPublished()
    {
        var node = Node(UserId);
        var created = Version(node, 1, UserId);
        var published = Version(node, 2, OtherUserId, UserId, ContentVersionState.Published, publishedUtc: DateTime.UtcNow);
        _context.Set<ContentVersion>().AddRange(created, published);
        await _context.SaveChangesAsync();

        var json = JsonSerializer.SerializeToNode(await _contributor.ExportAsync(UserId.ToString()))!;

        Assert.Multiple(() =>
        {
            Assert.That(json["Items"]!.AsArray(), Has.Count.EqualTo(1));
            Assert.That(json["Items"]![0]!["Id"]!.GetValue<Guid>(), Is.EqualTo(node.Id));
            Assert.That(json["Versions"]!.AsArray(), Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task Export_ListsTheScheduledPublishesTheUserSet()
    {
        var due = DateTime.UtcNow.AddDays(3);
        var (mine, theirs) = (Node(), Node());
        _context.Set<ContentVersion>().AddRange(Version(mine, 1, UserId, start: due), Version(theirs, 1, OtherUserId, start: due));
        await _context.SaveChangesAsync();

        var json = JsonSerializer.SerializeToNode(await _contributor.ExportAsync(UserId.ToString()))!;

        var scheduled = json["ScheduledPublishes"]!.AsArray();
        Assert.That(scheduled.Select(s => (s!["NodeId"]!.GetValue<Guid>(), s["Kind"]!.GetValue<string>(), s["DueUtc"]!.GetValue<DateTime>())),
            Is.EqualTo(new[] { (mine.Id, "Publish", due) }));
    }

    [Test]
    public async Task Export_WithNoData_ReturnsEmptyLists()
    {
        var json = JsonSerializer.SerializeToNode(await _contributor.ExportAsync(Guid.NewGuid().ToString()))!;

        Assert.Multiple(() =>
        {
            Assert.That(json["Items"]!.AsArray(), Is.Empty);
            Assert.That(json["Versions"]!.AsArray(), Is.Empty);
        });
    }

    [Test]
    public async Task Erase_WithInvalidId_DoesNothing()
    {
        Assert.That(async () => await _contributor.EraseAsync("bad"), Throws.Nothing);
    }

    [Test]
    public async Task Erase_CancelsTheUsersSchedules_AndClearsRecycleBinDeletedBy()
    {
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var startNode = Node();
        var start = Version(startNode, 1, UserId, createdUtc: now, start: now.AddDays(1));
        var endNode = Node();
        var end = Version(endNode, 1, UserId, state: ContentVersionState.Published, createdUtc: now,
            publishedUtc: now, end: now.AddDays(2));
        var entry = new RecycleBinEntryDTO
        {
            Id = Guid.NewGuid(), NodeId = startNode.Id, ContentTypeKey = "pages", Title = "T",
            DeletedUtc = now, DeletedBy = UserId,
        };
        var otherEntry = new RecycleBinEntryDTO
        {
            Id = Guid.NewGuid(), NodeId = endNode.Id, ContentTypeKey = "pages", Title = "T",
            DeletedUtc = now, DeletedBy = OtherUserId,
        };
        _context.Set<ContentVersion>().AddRange(start, end);
        _context.Set<RecycleBinEntryDTO>().AddRange(entry, otherEntry);
        await _context.SaveChangesAsync();

        await _contributor.EraseAsync(UserId.ToString());

        _context.ChangeTracker.Clear();
        var reloadedStart = await _context.Set<ContentVersion>().FirstAsync(v => v.Id == start.Id);
        var reloadedEnd = await _context.Set<ContentVersion>().FirstAsync(v => v.Id == end.Id);
        var reloadedEntry = await _context.Set<RecycleBinEntryDTO>().FirstAsync(e => e.Id == entry.Id);
        var reloadedOther = await _context.Set<RecycleBinEntryDTO>().FirstAsync(e => e.Id == otherEntry.Id);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedStart.PublishStartUtc, Is.Null);
            Assert.That(reloadedEnd.PublishEndUtc, Is.Null);
            Assert.That(reloadedEntry.DeletedBy, Is.Null);
            Assert.That(reloadedOther.DeletedBy, Is.EqualTo(OtherUserId));
        });
    }

    [Test]
    public async Task Erase_LeavesSchedulesSetBySomeoneElse_AndSavesNothingWhenUnchanged()
    {
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var node = Node();
        var earlier = Version(node, 1, OtherUserId, createdUtc: now.AddDays(-2), start: now.AddDays(1), current: false);
        var scheduled = Version(node, 2, UserId, createdUtc: now, start: now.AddDays(1));
        _context.Set<ContentVersion>().AddRange(earlier, scheduled);
        await _context.SaveChangesAsync();

        await _contributor.EraseAsync(UserId.ToString());

        _context.ChangeTracker.Clear();
        var reloaded = await _context.Set<ContentVersion>().FirstAsync(v => v.Id == scheduled.Id);
        Assert.That(reloaded.PublishStartUtc, Is.EqualTo(now.AddDays(1)));
    }

    [Test]
    public async Task Erase_WhenAnOlderVersionHasADifferentDate_StillResolvesTheScheduledVersionsAuthor()
    {
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var node = Node();
        var earlier = Version(node, 1, OtherUserId, createdUtc: now.AddDays(-2), start: now.AddDays(-1), current: false);
        var scheduled = Version(node, 2, UserId, createdUtc: now, start: now.AddDays(1));
        _context.Set<ContentVersion>().AddRange(earlier, scheduled);
        await _context.SaveChangesAsync();

        await _contributor.EraseAsync(UserId.ToString());

        _context.ChangeTracker.Clear();
        var reloaded = await _context.Set<ContentVersion>().FirstAsync(v => v.Id == scheduled.Id);
        Assert.That(reloaded.PublishStartUtc, Is.Null);
    }

    [Test]
    public async Task Erase_WithNoData_DoesNotSave()
    {
        await _contributor.EraseAsync(UserId.ToString());
        Assert.That(_context.ChangeTracker.HasChanges(), Is.False);
    }

    [Test]
    public async Task ListScheduledPublishes_ListsStartsAndEndsForTheUser_InTheTenant()
    {
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var node = Node();
        var start = Version(node, 1, UserId, createdUtc: now, start: now.AddDays(2));
        var endNode = Node();
        var end = Version(endNode, 1, UserId, state: ContentVersionState.Published, createdUtc: now,
            publishedUtc: now, end: now.AddDays(1));
        _context.Set<ContentVersion>().AddRange(start, end);
        await _context.SaveChangesAsync();

        var list = await _contributor.ListScheduledPublishesAsync(UserId.ToString());

        Assert.Multiple(() =>
        {
            Assert.That(list, Has.Count.EqualTo(2));
            Assert.That(list[0].Kind, Is.EqualTo("Unpublish"));
            Assert.That(list[0].TenantId, Is.EqualTo(TenantId));
            Assert.That(list[1].Kind, Is.EqualTo("Publish"));
        });
    }

    [Test]
    public async Task ListScheduledPublishes_WithInvalidId_IsEmpty()
    {
        Assert.That(await _contributor.ListScheduledPublishesAsync("bad"), Is.Empty);
    }

    [Test]
    public async Task ListScheduledPublishes_WithoutTenantContext_UsesEmptyTenant()
    {
        var node = Node();
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        _context.Set<ContentVersion>().Add(Version(node, 1, UserId, createdUtc: now, start: now.AddDays(1)));
        await _context.SaveChangesAsync();
        var contributor = new ContentPersonalDataContributor(_context);

        var list = await contributor.ListScheduledPublishesAsync(UserId.ToString());

        Assert.That(list.Single().TenantId, Is.EqualTo(Guid.Empty));
    }

    [Test]
    public async Task Sites_AreThoseOfTheItemsTheUserCreatedChangedPublishedOrDeleted()
    {
        var sites = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        ContentNode On(Guid? site, Guid? createdBy = null)
        {
            var node = Node(createdBy);
            node.SiteId = site;
            return node;
        }
        var (changed, published, others) = (On(sites[1]), On(sites[2]), On(sites[4], OtherUserId));
        On(sites[0], UserId);
        On(null, UserId);
        _context.Set<ContentVersion>().AddRange(
            Version(changed, 1, UserId), Version(published, 1, OtherUserId, UserId), Version(others, 1, OtherUserId));
        _context.Set<RecycleBinEntryDTO>().Add(new RecycleBinEntryDTO { Id = Guid.NewGuid(), SiteId = sites[3], DeletedBy = UserId });
        await _context.SaveChangesAsync();

        Assert.Multiple(async () =>
        {
            Assert.That(await _contributor.SitesAsync(UserId.ToString()),
                Is.EquivalentTo(new Guid?[] { sites[0], sites[1], sites[2], sites[3], null }));
            Assert.That(await _contributor.SitesAsync("not-a-guid"), Is.Empty);
        });
    }

    [Test]
    public async Task Sites_AreNoneForAContributorThatNamesNone()
    {
        IPersonalDataContributor contributor = new NoSites();

        Assert.That(await contributor.SitesAsync(UserId.ToString()), Is.Empty);
    }

    private sealed class NoSites : IPersonalDataContributor
    {
        public string SectionName => "None";
        public PersonalDataStore Store => PersonalDataStore.Tenant;
        public Task<object?> ExportAsync(string userId, CancellationToken ct = default) => Task.FromResult<object?>(null);
        public Task EraseAsync(string userId, CancellationToken ct = default) => Task.CompletedTask;
    }
}
