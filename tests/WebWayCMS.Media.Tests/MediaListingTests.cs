using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Media;

namespace WebWayCMS.Data.Tests;

/// <summary>A list of files leaves out those the user is not served, and still fills its pages.</summary>
[TestFixture]
public class MediaListingTests
{
    private IMediaLibrary _library = null!;
    private IMediaAccess _access = null!;
    private List<MediaBlobDTO> _files = null!;

    [SetUp]
    public void SetUp()
    {
        _files = Enumerable.Range(0, MediaListing.BatchSize + 50).Select(i => new MediaBlobDTO { Hash = $"h{i}" }).ToList();
        _library = Substitute.For<IMediaLibrary>();
        _library.ListAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(c => _files.Skip(c.ArgAt<int>(0)).Take(c.ArgAt<int>(1)).ToList());
        _access = Substitute.For<IMediaAccess>();
        // Every odd file is refused.
        _access.RefusedAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<IReadOnlyCollection<string>>().Where(h => int.Parse(h[1..]) % 2 == 1).ToHashSet());
    }

    private async Task<string[]> Page(int skip, int take) => (await _library.ListVisibleAsync(_access, skip, take)).Select(b => b.Hash).ToArray();

    [Test]
    public async Task ListVisibleAsync_SkipsAndTakesVisibleFilesOnly()
    {
        Assert.Multiple(async () =>
        {
            Assert.That(await Page(0, 3), Is.EqualTo(new[] { "h0", "h2", "h4" }));
            Assert.That(await Page(2, 2), Is.EqualTo(new[] { "h4", "h6" }));
            Assert.That(await Page(-1, 0), Is.EqualTo(new[] { "h0" }), "as the library reads them");
        });
    }

    [Test]
    public async Task ListVisibleAsync_ReadsOnUntilThePageIsFull_OrTheLibraryEnds()
    {
        var perBatch = MediaListing.BatchSize / 2;

        Assert.Multiple(async () =>
        {
            Assert.That(await Page(perBatch - 1, 2), Is.EqualTo(new[] { $"h{MediaListing.BatchSize - 2}", $"h{MediaListing.BatchSize}" }));
            Assert.That(await Page(perBatch + 24, 10), Is.EqualTo(new[] { $"h{MediaListing.BatchSize + 48}" }));
            Assert.That(await Page(int.MaxValue, int.MaxValue), Is.Empty);
        });
    }

    [Test]
    public async Task ListVisibleAsync_WithoutTheAccessCheck_ReadsThePage()
    {
        var page = await _library.ListVisibleAsync(null, 5, 2);

        Assert.That(page.Select(b => b.Hash), Is.EqualTo(new[] { "h5", "h6" }));
        await _library.Received(1).ListAsync(5, 2, Arg.Any<CancellationToken>());
        Assert.That(() => MediaListing.ListVisibleAsync(null!, _access, 0, 1), Throws.TypeOf<ArgumentNullException>());
    }
}
