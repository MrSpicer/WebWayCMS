using NUnit.Framework;

using WebWayCMS.Media;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class MediaUrlTests
{
    private const string Hash = "abc123";

    [Test]
    public void For_NullOrWhitespaceHash_ReturnsEmpty()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MediaUrl.For(null), Is.Empty);
            Assert.That(MediaUrl.For(""), Is.Empty);
            Assert.That(MediaUrl.For("   "), Is.Empty);
        });
    }

    [Test]
    public void For_NoFileName_UsesFallbackTail() =>
        Assert.That(MediaUrl.For(Hash), Is.EqualTo($"/media/{Hash}/{MediaUrl.FallbackFileName}"));

    [Test]
    public void For_KeepsSafeFileName() =>
        Assert.That(MediaUrl.For(Hash, "photo_1-final.png"), Is.EqualTo($"/media/{Hash}/photo_1-final.png"));

    [Test]
    public void For_ReplacesSpacesWithHyphens() =>
        Assert.That(MediaUrl.For(Hash, "my holiday photo.jpg"), Is.EqualTo($"/media/{Hash}/my-holiday-photo.jpg"));

    [TestCase("photo", "image/png", "photo.png")]
    [TestCase("photo", "image/jpeg", "photo.jpg")]
    [TestCase("photo", "image/gif", "photo.gif")]
    [TestCase("photo", "image/webp", "photo.webp")]
    [TestCase("photo", " IMAGE/PNG ", "photo.png")]
    [TestCase("photo.png", "image/png", "photo.png")]
    [TestCase("photo.PNG", "image/png", "photo.PNG")]
    [TestCase("photo.jpeg", "image/jpeg", "photo.jpeg")]
    [TestCase("photo.png", "image/webp", "photo.png.webp")]
    [TestCase("photo", "application/octet-stream", "photo")]
    [TestCase("photo", null, "photo")]
    [TestCase("photo", "", "photo")]
    public void WithExtension_AddsTheContentTypesExtensionWhenMissing(string fileName, string? contentType, string expected) =>
        Assert.That(MediaUrl.WithExtension(fileName, contentType), Is.EqualTo(expected));

    [Test]
    public void For_NoFileNameWithContentType_GivesTheFallbackAnExtension() =>
        Assert.That(MediaUrl.For(Hash, null, "image/png"), Is.EqualTo($"/media/{Hash}/{MediaUrl.FallbackFileName}.png"));

    [Test]
    public void For_ExtensionlessFileNameWithContentType_AppendsExtension() =>
        Assert.That(MediaUrl.For(Hash, "my photo", "image/jpeg"), Is.EqualTo($"/media/{Hash}/my-photo.jpg"));

    [Test]
    public void SafeFileName_StripsDirectoryComponents()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MediaUrl.SafeFileName("/etc/passwd"), Is.EqualTo("passwd"));
            Assert.That(MediaUrl.SafeFileName(@"C:\windows\evil.png"), Is.EqualTo("evil.png"));
        });
    }

    [Test]
    public void SafeFileName_DropsUnsafeCharacters() =>
        Assert.That(MediaUrl.SafeFileName("a?b#c%d&e.png"), Is.EqualTo("abcde.png"));

    [Test]
    public void SafeFileName_NullOrWhitespace_ReturnsFallback()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MediaUrl.SafeFileName(null), Is.EqualTo(MediaUrl.FallbackFileName));
            Assert.That(MediaUrl.SafeFileName("  "), Is.EqualTo(MediaUrl.FallbackFileName));
        });
    }

    [Test]
    public void SafeFileName_AllCharactersStripped_ReturnsFallback() =>
        Assert.That(MediaUrl.SafeFileName("???"), Is.EqualTo(MediaUrl.FallbackFileName));

    [Test]
    public void SafeFileName_TrimsLeadingAndTrailingDotsAndHyphens() =>
        Assert.That(MediaUrl.SafeFileName("..hidden.png.."), Is.EqualTo("hidden.png"));

    [Test]
    public void SafeFileName_OnlyDots_ReturnsFallback() =>
        Assert.That(MediaUrl.SafeFileName("..."), Is.EqualTo(MediaUrl.FallbackFileName));
}
