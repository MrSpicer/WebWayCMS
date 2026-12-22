using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Core.Tests;

/// <summary>The media endpoint asks who may see a file before it answers, a 304 included.</summary>
[TestFixture]
public class MediaControllerAccessTests
{
    private const string Hash = "d3adb33f";

    private IMediaLibrary _library = null!;
    private IMediaAccess _access = null!;
    private MediaController _controller = null!;

    [SetUp]
    public void SetUp()
    {
        _library = Substitute.For<IMediaLibrary>();
        _library.GetMetadataAsync(Hash, Arg.Any<CancellationToken>())
            .Returns(new MediaBlobDTO { Hash = Hash, ContentType = "image/png", OriginalFileName = "a.png" });
        _library.GetBytesAsync(Hash, Arg.Any<CancellationToken>()).Returns([1, 2, 3]);
        _access = Substitute.For<IMediaAccess>();
        _controller = new MediaController(_library, _access)
        {
            ControllerContext = new ControllerContext { HttpContext = new MvcHarness().NewHttpContext([]) },
        };
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Get_AFileTheVisitorMayNotSee_IsNotFound_EvenForAMatchingETag(bool conditional)
    {
        _access.CheckAsync(Hash, Arg.Any<CancellationToken>()).Returns(MediaAccessLevel.Refused);
        if (conditional)
            _controller.Request.Headers.IfNoneMatch = $"\"{Hash}\"";

        var result = await _controller.Get(Hash, null);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
        await _library.DidNotReceiveWithAnyArgs().GetBytesAsync(default!, default);
    }

    [Test]
    public async Task Get_AFileOnlySomeMaySee_IsKeptOutOfEveryCache()
    {
        _access.CheckAsync(Hash, Arg.Any<CancellationToken>()).Returns(MediaAccessLevel.Private);

        var result = await _controller.Get(Hash, null);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<FileContentResult>());
            Assert.That(_controller.Response.Headers[HeaderNames.CacheControl].ToString(), Is.EqualTo(MediaController.PrivateCacheControlValue));
        });
    }

    [Test]
    public async Task Get_APublicFile_IsCachedPublicly()
    {
        _access.CheckAsync(Hash, Arg.Any<CancellationToken>()).Returns(MediaAccessLevel.Public);

        await _controller.Get(Hash, null);

        Assert.That(_controller.Response.Headers[HeaderNames.CacheControl].ToString(), Is.EqualTo(MediaController.CacheControlValue));
    }
}
