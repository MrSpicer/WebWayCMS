using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Api;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Media;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class MediaSiteSettingsTests
{
    private sealed class Settings : ISiteSettings
    {
        public Dictionary<string, string?> Values { get; } = new();
        public string? Get(string key) => Values.GetValueOrDefault(key);
        public TOptions Bind<TOptions>(string sectionName) where TOptions : class, new() => new();
        public Task<(bool Success, string? ErrorMessage)> SetAsync(Data.Models.SiteSettingScope scope, Guid scopeId, string key, string value, bool isSecret, CancellationToken ct = default)
            => Task.FromResult((true, (string?)null));
        public Task<IReadOnlyList<SiteSettingView>> ListAsync(Data.Models.SiteSettingScope scope, Guid scopeId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<SiteSettingView>>([]);
    }

    private static FormFile File(int length)
    {
        var bytes = new byte[Math.Max(length, 4)];
        bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;
        return new FormFile(new MemoryStream(bytes), 0, length, "file", "a.png");
    }

    [Test]
    public async Task Upload_UsesPerSiteMaxAndAllowedTypes()
    {
        var library = Substitute.For<IMediaLibrary>();
        library.AddAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((true, (string?)null, new MediaBlobDTO { Hash = "h" }));
        var settings = new Settings();
        settings.Values["Media:MaxUploadBytes"] = "2";
        settings.Values["Media:AllowedContentTypes"] = "image/jpeg";
        var controller = new MediaApiController(library, Options.Create(new MediaOptions { MaxUploadBytes = 100 }), settings);

        var tooLarge = await controller.Upload(File(3), default);
        settings.Values["Media:MaxUploadBytes"] = "bad";
        settings.Values["Media:AllowedContentTypes"] = null;
        var notAllowed = await controller.Upload(File(6), default);

        Assert.Multiple(() =>
        {
            Assert.That(tooLarge, Is.InstanceOf<BadRequestObjectResult>());
            Assert.That(notAllowed, Is.InstanceOf<BadRequestObjectResult>());
        });
    }

    [Test]
    public async Task SeedMediaResolver_UsesSiteMax()
    {
        var library = Substitute.For<IMediaLibrary>();
        library.AddAsync(Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns((true, (string?)null, new MediaBlobDTO { Hash = "h" }));
        var settings = new Settings();
        settings.Values["Media:MaxUploadBytes"] = "2";
        var resolver = new SeedMediaResolver(library, 100, settings);
        var invalid = new Settings();
        invalid.Values["Media:MaxUploadBytes"] = "bad";
        var fallback = new SeedMediaResolver(library, 100, invalid);
        var dir = Path.Combine(Path.GetTempPath(), "wwcms-seedmedia-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "tiny.png");
            var bytes = new byte[24];
            bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;
            bytes[4] = 0x0D; bytes[5] = 0x0A; bytes[6] = 0x1A; bytes[7] = 0x0A;
            bytes[12] = (byte)'I'; bytes[13] = (byte)'H'; bytes[14] = (byte)'D'; bytes[15] = (byte)'R';
            bytes[19] = 2; bytes[23] = 2;
            await System.IO.File.WriteAllBytesAsync(file, bytes);
            var overlay = System.Text.Json.Nodes.JsonNode.Parse("{\"a\":\"@media:tiny.png\"}")!.AsObject();
            var unresolved = await resolver.SubstituteAsync(overlay, new WebWayCMS.Services.ContentSeeding.ContentSeedSource(Path.Combine(dir, "seed.json"), "{}"));
            Assert.That(unresolved, Is.EqualTo(new[] { "tiny.png" }));
            invalid.Values["Media:MaxUploadBytes"] = "0";
            var fresh = System.Text.Json.Nodes.JsonNode.Parse("{\"a\":\"@media:tiny.png\"}")!.AsObject();
            Assert.That(await fallback.SubstituteAsync(fresh,
                new WebWayCMS.Services.ContentSeeding.ContentSeedSource(Path.Combine(dir, "seed.json"), "{}")), Is.Empty);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
