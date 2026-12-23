using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.PageSets;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Models.PageHistory;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class PageHistoryModelAuthorNamesTests
{
    private readonly Guid _pageNodeId = Guid.NewGuid();
    private IPageHistoryService _history = null!;
    private IContentStore<PageDTO> _pageStore = null!;
    private IContentStore<ContentZoneDTO> _zoneStore = null!;
    private IUserAdminService _users = null!;

    [SetUp]
    public void SetUp()
    {
        _history = Substitute.For<IPageHistoryService>();
        _pageStore = Substitute.For<IContentStore<PageDTO>>();
        _zoneStore = Substitute.For<IContentStore<ContentZoneDTO>>();
        _users = Substitute.For<IUserAdminService>();
        _pageStore.GetCurrentDraftAsync(_pageNodeId, Arg.Any<CancellationToken>()).Returns(Page());
    }

    private PageDTO Page() => new()
    {
        VersionId = Guid.NewGuid(),
        ControllerName = "GenericPage",
        Version = new ContentVersion { NodeId = _pageNodeId, Title = "Current" },
    };

    private PageSetSnapshot Entry(Guid? createdBy) => new()
    {
        Id = Guid.NewGuid(),
        PageNodeId = _pageNodeId,
        PageVersionId = Guid.NewGuid(),
        CreatedBy = createdBy,
        CreatedUtc = DateTime.UtcNow,
        ItemCount = 0,
        Items = [],
    };

    private PageHistoryModel Model() => new(_history, _pageStore, _zoneStore, RegistrySubstitutes.Widgets(),
        Substitute.For<IPageSetService>(), users: _users);

    [Test]
    public async Task GetIndexAsync_FillsKnownAuthorNames_AndLeavesMissingOnesNull()
    {
        var known = Guid.NewGuid();
        var missing = Guid.NewGuid();
        var entries = new List<PageSetSnapshot> { Entry(known), Entry(missing), Entry(null) };
        _history.ListPageAsync(_pageNodeId, 0, IPageHistoryService.DefaultPageSize, Arg.Any<CancellationToken>())
            .Returns((entries, 3));
        _users.GetDisplayNamesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string> { [known.ToString()] = "User One" });

        var index = await Model().GetIndexAsync(_pageNodeId);

        Assert.Multiple(() =>
        {
            Assert.That(index!.Entries[0].CreatedByName, Is.EqualTo("User One"));
            Assert.That(index.Entries[1].CreatedBy, Is.EqualTo(missing));
            Assert.That(index.Entries[1].CreatedByName, Is.Null);
            Assert.That(index.Entries[2].CreatedByName, Is.Null);
        });
    }

    [Test]
    public async Task GetIndexAsync_NoAuthors_SkipsTheLookup()
    {
        _history.ListPageAsync(_pageNodeId, 0, IPageHistoryService.DefaultPageSize, Arg.Any<CancellationToken>())
            .Returns(([Entry(null)], 1));

        var index = await Model().GetIndexAsync(_pageNodeId);

        Assert.That(index!.Entries.Single().CreatedByName, Is.Null);
        await _users.DidNotReceiveWithAnyArgs().GetDisplayNamesAsync(default!, default);
    }

    [Test]
    public async Task GetEntryAsync_FillsTheAuthorName()
    {
        var author = Guid.NewGuid();
        var entry = Entry(author);
        var state = new PageSetState(Page(), []);
        _history.GetAsync(entry.Id, Arg.Any<CancellationToken>()).Returns(entry);
        _history.GetSnapshotStateAsync(entry.Id, Arg.Any<CancellationToken>()).Returns(state);
        _users.GetDisplayNamesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string> { [author.ToString()] = "User One" });

        var vm = await Model().GetEntryAsync(_pageNodeId, entry.Id);

        Assert.That(vm!.Entry.CreatedByName, Is.EqualTo("User One"));
    }
}
