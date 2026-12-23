using System.Reflection;

using Microsoft.AspNetCore.Razor.Hosting;

using NUnit.Framework;

using ThemeFixture;

using WebWayCMS.Data.Services.Themes;
using WebWayCMS.Startup;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class ThemeManifestReaderTests
{
    [Test]
    public void Read_ValidThemeAssembly_ReadsManifestAndAssemblyName()
    {
        var theme = ThemeManifestReader.Read(FixtureMarker.Assembly);

        Assert.Multiple(() =>
        {
            Assert.That(theme.Name, Is.EqualTo("TestTheme"));
            Assert.That(theme.Title, Is.EqualTo("Test Theme"));
            Assert.That(theme.AssemblyName, Is.EqualTo("ThemeFixture"));
            Assert.That(theme.SupportsPublic, Is.True);
            Assert.That(theme.SupportsAdmin, Is.True);
            Assert.That(theme.Manifest.Admin!.Styles, Is.EqualTo(new[] { "css/admin.css" }));
            Assert.That(theme.Manifest.Account!.Styles, Is.EqualTo(new[] { "css/account.css" }));
            Assert.That(theme.Manifest.ExternalOrigins["font-src"], Is.EqualTo(new[] { "https://fonts.example.com" }));
        });
    }

    [Test]
    public void Read_AssemblyWithoutManifest_Throws()
    {
        Assert.That(() => ThemeManifestReader.Read(typeof(ThemeManifestReader).Assembly),
            Throws.InvalidOperationException.With.Message.Contains("no embedded theme.json"));
    }

    [Test]
    public void FindManifestResource_ExactSuffixAndErrors()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ThemeManifestReader.FindManifestResource(["theme.json"], "A"), Is.EqualTo("theme.json"));
            Assert.That(ThemeManifestReader.FindManifestResource(["Acme.theme.json"], "A"), Is.EqualTo("Acme.theme.json"));
            Assert.That(() => ThemeManifestReader.FindManifestResource(["other.json"], "A"),
                Throws.InvalidOperationException.With.Message.Contains("no embedded theme.json"));
            Assert.That(() => ThemeManifestReader.FindManifestResource(["theme.json", "Acme.theme.json"], "A"),
                Throws.InvalidOperationException.With.Message.Contains("more than one embedded theme.json"));
        });
    }

    [Test]
    public void ParseManifest_InvalidJsonOrNull_Throws()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => ThemeManifestReader.ParseManifest("{"), Throws.InvalidOperationException.With.Message.Contains("not valid JSON"));
            Assert.That(() => ThemeManifestReader.ParseManifest("null"), Throws.InvalidOperationException.With.Message.Contains("empty"));
        });
    }

    [TestCase("", "single safe path segment")]
    [TestCase("   ", "single safe path segment")]
    [TestCase(" a", "single safe path segment")]
    [TestCase(".", "single safe path segment")]
    [TestCase("..", "single safe path segment")]
    [TestCase("a/b", "single safe path segment")]
    [TestCase("-a", "single safe path segment")]
    [TestCase("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyz", "single safe path segment")]
    [TestCase("a", null)]
    public void ValidateManifest_InvalidName_ThrowsOrAccepts(string name, string? expectedError)
    {
        var json = "{\"name\":\"" + name + "\",\"supports\":[\"public\"]}";
        if (expectedError != null)
        {
            Assert.That(() => ThemeManifestReader.ParseManifest(json),
                Throws.InvalidOperationException.With.Message.Contains(expectedError));
        }
        else
        {
            Assert.That(ThemeManifestReader.ParseManifest(json).Name, Is.EqualTo(name));
        }
    }

    [Test]
    public void ValidateManifest_NameWhitespaceAndLongTitleAndSupports_AreValidated()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"title\":\"" + new string('x', 257) + "\",\"supports\":[\"public\"]}"),
                Throws.InvalidOperationException.With.Message.Contains("title"));
            Assert.That(() => ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"supports\":[]}"),
                Throws.InvalidOperationException.With.Message.Contains("no supports"));
            Assert.That(() => ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"supports\":[\"other\"]}"),
                Throws.InvalidOperationException.With.Message.Contains("unknown support"));
            Assert.That(() => ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"supports\":[\"public\",\"PUBLIC\"]}"),
                Throws.InvalidOperationException.With.Message.Contains("more than once"));

            var parsed = ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"title\":\"A\",\"supports\":[\"admin\",\"public\"]}");
            Assert.That(parsed.Title, Is.EqualTo("A"));
            Assert.That(parsed.Supports, Is.EqualTo(new[] { "admin", "public" }));

            var untitled = ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"supports\":[\"public\"]}");
            Assert.That(untitled.Title, Is.EqualTo("a"));
        });
    }

    [TestCase("css/../admin.css")]
    [TestCase("css\\admin.css")]
    [TestCase("/css/admin.css")]
    [TestCase("~/css/admin.css")]
    [TestCase("")]
    [TestCase("css//admin.css")]
    public void ValidateManifest_InvalidStylePath_Throws(string style)
    {
        var json = "{\"name\":\"a\",\"supports\":[\"public\"],\"admin\":{\"styles\":[\"" + style.Replace("\\", "\\\\") + "\"]}}";
        Assert.That(() => ThemeManifestReader.ParseManifest(json),
            Throws.InvalidOperationException.With.Message.Contains("invalid admin style"));
    }

    [Test]
    public void ValidateManifest_AccountStylesAndExternalOrigins_AreValidated()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"supports\":[\"public\"],\"account\":null}").Account, Is.Null);

            var valid = ThemeManifestReader.ParseManifest(
                "{\"name\":\"a\",\"supports\":[\"public\"],\"admin\":{\"styles\":[\"css/a.css\"]},\"account\":{\"styles\":[\"css/b.css\"]},\"externalOrigins\":{\"font-src\":[\"https://x\"]}}");
            Assert.That(valid.Admin!.Styles, Is.EqualTo(new[] { "css/a.css" }));
            Assert.That(valid.Account!.Styles, Is.EqualTo(new[] { "css/b.css" }));

            Assert.That(() => ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"supports\":[\"public\"],\"externalOrigins\":{\"\":[\"https://x\"]}}"),
                Throws.InvalidOperationException.With.Message.Contains("no directive"));
            Assert.That(() => ThemeManifestReader.ParseManifest("{\"name\":\"a\",\"supports\":[\"public\"],\"externalOrigins\":{\"font-src\":[\"\"]}}"),
                Throws.InvalidOperationException.With.Message.Contains("empty external origin"));
        });
    }

    [Test]
    public void ValidateCompiledItems_ValidatesPrefixAndRequiredViews()
    {
        var items = new RazorCompiledItemLoader().LoadItems(FixtureMarker.Assembly);

        Assert.Multiple(() =>
        {
            Assert.That(() => ThemeManifestReader.ValidateCompiledItems("TestTheme", items), Throws.Nothing);
            Assert.That(() => ThemeManifestReader.ValidateCompiledItems("Other", items),
                Throws.InvalidOperationException.With.Message.Contains("outside"));
            Assert.That(() => ThemeManifestReader.ValidateCompiledItems("TestTheme", []),
                Throws.InvalidOperationException.With.Message.Contains("_ViewStart.cshtml"));
            Assert.That(() => ThemeManifestReader.ValidateCompiledItems("TestTheme",
                    items.Where(i => !i.Identifier.EndsWith("_ViewImports.cshtml", StringComparison.OrdinalIgnoreCase)).ToList()),
                Throws.InvalidOperationException.With.Message.Contains("_ViewImports.cshtml"));
        });
    }
}
