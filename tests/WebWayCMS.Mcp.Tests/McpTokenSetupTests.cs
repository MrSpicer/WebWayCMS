using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Hosting;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class McpTokenSetupTests
{
    [TestCase(null, "/mcp")]
    [TestCase("/agents", "/agents")]
    public void For_IsAnMcpJson_WithThePublicUrlAndTheToken(string? configured, string path)
    {
        var urls = Substitute.For<IPublicUrlBuilder>();
        urls.Absolute(path).Returns("https://cms.example" + path);
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton(urls)
                .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Mcp:Path"] = configured }).Build())
                .BuildServiceProvider(),
        };

        var server = JsonDocument.Parse(McpTokenSetup.For(http, "wwc_x").Code).RootElement.GetProperty("mcpServers").GetProperty("webwaycms");

        Assert.Multiple(() =>
        {
            Assert.That(server.GetProperty("url").GetString(), Is.EqualTo("https://cms.example" + path));
            Assert.That(server.GetProperty("headers").GetProperty("Authorization").GetString(), Is.EqualTo("Bearer wwc_x"));
        });
    }

    [Test]
    public void For_NullContext_Throws() => Assert.That(() => McpTokenSetup.For(null!, "x"), Throws.ArgumentNullException);
}
