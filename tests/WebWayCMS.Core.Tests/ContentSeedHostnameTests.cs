using System.Text.Json;

using NUnit.Framework;

using WebWayCMS.Content;
using WebWayCMS.Data.Models;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ContentSeedHostnameTests
{
    private static ContentSeedHostname? Read(string json) => JsonSerializer.Deserialize<ContentSeedHostname>(json, ContentFieldMerger.JsonOptions);

    [TestCase("\"www.example.com\"", SiteHostnameKind.Both)]
    [TestCase("{ \"name\": \"www.example.com\" }", SiteHostnameKind.Both)]
    [TestCase("{ \"Name\": \"www.example.com\", \"kind\": \"public\" }", SiteHostnameKind.Public)]
    [TestCase("{ \"kind\": \"Admin\", \"name\": \"www.example.com\" }", SiteHostnameKind.Admin)]
    public void Read_StringOrObject(string json, SiteHostnameKind kind)
        => Assert.That(Read(json), Is.EqualTo(new ContentSeedHostname("www.example.com", kind)));

    [TestCase("5")]
    [TestCase("{ \"name\": \"a\", \"kind\": \"Pubic\" }")]
    [TestCase("{ \"name\": \"a\", \"kind\": 1 }")]
    [TestCase("{ \"name\": \"a\", \"knd\": \"Public\" }")]
    public void Read_AnythingElse_IsAnError_NeverBoth(string json)
        => Assert.That(() => Read(json), Throws.TypeOf<JsonException>());

    [Test]
    public void Write_RoundTrips()
    {
        var hostname = new ContentSeedHostname("a.example.com", SiteHostnameKind.Admin);

        Assert.That(Read(JsonSerializer.Serialize(hostname)), Is.EqualTo(hostname));
    }
}
