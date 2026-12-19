using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Data.Services.PageSets;

namespace WebWayCMS.Data.Tests.PageSets;

[TestFixture]
public class PageSetRecorderTests
{
    private readonly Guid _root = Guid.NewGuid();

    [Test]
    public void Constructor_NullHandlers_Throws()
        => Assert.That(() => new PageSetRecorder(null!), Throws.ArgumentNullException);

    [Test]
    public async Task AFailingHandler_NeitherFailsTheWrite_NorStopsTheNextOne()
    {
        var failing = Substitute.For<IPageSetChangeHandler>();
        failing.DraftChangedAsync(default, default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("x"));
        failing.PublishedAsync(default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("x"));
        var next = Substitute.For<IPageSetChangeHandler>();
        var recorder = new PageSetRecorder([failing, next]);

        await recorder.RecordDraftAsync(_root, "Page edited");
        await recorder.RecordPublishedAsync(_root);

        await next.Received(1).DraftChangedAsync(_root, "Page edited", Arg.Any<CancellationToken>());
        await next.Received(1).PublishedAsync(_root, Arg.Any<CancellationToken>());
    }

    [Test]
    public void ACancelledHandler_CancelsTheCaller()
    {
        var handler = Substitute.For<IPageSetChangeHandler>();
        handler.PublishedAsync(default, default).ThrowsAsyncForAnyArgs(new OperationCanceledException());

        Assert.That(() => new PageSetRecorder([handler]).RecordPublishedAsync(_root), Throws.InstanceOf<OperationCanceledException>());
    }
}
