using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using NUnit.Framework;

using WebWayCMS.Controllers.Api;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Mapping;
using WebWayCMS.Media;
using WebWayCMS.Models.Image;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class MediaApiControllerTests
{
    private readonly IMediaLibrary _library = Substitute.For<IMediaLibrary>();

    private MediaApiController Controller(MediaOptions? options = null) => new(_library, Options.Create(options ?? new MediaOptions()));

    private static FormFile File(byte[] bytes) => new(new MemoryStream(bytes), 0, bytes.Length, "file", "a.png");

    [Test]
    public void Constructors_NullDependency_Throw()
    {
        var store = Substitute.For<IContentStore<ImageDTO>>();
        var mapper = Substitute.For<IMapper>();
        Assert.Multiple(() =>
        {
            Assert.That(() => new MediaApiController(null!, Options.Create(new MediaOptions())), Throws.ArgumentNullException);
            Assert.That(() => new MediaApiController(_library, null!), Throws.ArgumentNullException);
            Assert.That(() => new MediaApiController(_library, Options.Create<MediaOptions>(null!)), Throws.ArgumentNullException);
            Assert.That(() => new ImageReader(null!, mapper, _library), Throws.ArgumentNullException);
            Assert.That(() => new ImageReader(store, null!, _library), Throws.ArgumentNullException);
            Assert.That(() => new ImageReader(store, mapper, null!), Throws.ArgumentNullException);
            Assert.That(() => new ImageSocialImageSource(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task Upload_RefusesNothingTooLargeAndNotAnImage()
    {
        var none = await Controller().Upload(null, default);
        var large = await Controller(new MediaOptions { MaxUploadBytes = 2 }).Upload(File([1, 2, 3]), default);
        var text = await Controller().Upload(File("not an image"u8.ToArray()), default);

        Assert.Multiple(() =>
        {
            foreach (var result in new[] { none, large, text })
                Assert.That(result, Is.InstanceOf<BadRequestObjectResult>());
        });
        await _library.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, default!, default, default, default);
    }

    [Test]
    public async Task List_ReturnsTheBlobs_OrAnErrorWhenTheLibraryFails()
    {
        _library.ListAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        var ok = await Controller().List();
        _library.ListAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException());
        var failed = await Controller().List();

        Assert.Multiple(() =>
        {
            Assert.That(ok, Is.InstanceOf<OkObjectResult>());
            Assert.That(((ObjectResult)failed).StatusCode, Is.EqualTo(500));
        });
    }

    [Test]
    public async Task Delete_ReportsTheLibrarysRefusal()
    {
        _library.DeleteAsync("used", Arg.Any<CancellationToken>()).Returns((false, (string?)"in use"));
        _library.DeleteAsync("free", Arg.Any<CancellationToken>()).Returns((true, (string?)null));

        Assert.That(await Controller().Delete("used", default), Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(await Controller().Delete("free", default), Is.InstanceOf<OkObjectResult>());
    }

    [Test]
    public async Task SocialImage_IsTheImagesUrl_OrNothing()
    {
        var images = Substitute.For<IImageReader>();
        var known = Guid.NewGuid();
        images.GetViewModelByNodeIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((ImageViewModel?)null);
        var source = new ImageSocialImageSource(images);

        Assert.That(await source.GetAsync(known), Is.Null);
    }
}
