using NUnit.Framework;

using WebWayCMS.Attributes;

namespace WebWayCMS.Forms.Tests;

/// <summary>The format a Url or Email field's value must have.</summary>
[TestFixture]
public class FormPropertyFormatTests
{
    [TestCase("")]
    [TestCase("  ")]
    [TestCase("/")]
    [TestCase("/about?x=1#top")]
    [TestCase("https://example.com/a")]
    [TestCase(" HTTP://EXAMPLE.COM ")]
    [TestCase("mailto:a@example.com")]
    [TestCase("TEL:+4712345678")]
    public void IsUrl_ALinkAVisitorMayFollow_Passes(string url)
        => Assert.That(FormPropertyConstraints.IsUrl(url), Is.True);

    [TestCase("javascript:alert(1)")]
    [TestCase(" JavaScript:alert(1)")]
    [TestCase("java\nscript:alert(1)")]
    [TestCase("data:text/html,x")]
    [TestCase("//evil.example")]
    [TestCase("/\\evil.example")]
    [TestCase("about")]
    [TestCase("ftp://example.com")]
    [TestCase("http:example.com")]
    [TestCase("https://")]
    [TestCase("mailto:")]
    [TestCase("tel:")]
    [TestCase("/a\tb")]
    public void IsUrl_AnythingElse_IsRefused(string url)
        => Assert.That(FormPropertyConstraints.IsUrl(url), Is.False);

    [TestCase("", true)]
    [TestCase(" a.b+c@example.co.uk ", true)]
    [TestCase("a@localhost", true)]
    [TestCase("a", false)]
    [TestCase("a@", false)]
    [TestCase("a@b@c", false)]
    [TestCase("a@example.com, b@example.com", false)]
    [TestCase("Ann <a@example.com>", false)]
    public void IsEmail_IsOnePlainAddress(string text, bool expected)
        => Assert.That(FormPropertyConstraints.IsEmail(text), Is.EqualTo(expected));

    [Test]
    public void Check_AWrongFormat_IsReportedOnce_AfterThePattern()
    {
        static IReadOnlyList<string> Check(object value, EditorType type, string? pattern = null)
            => FormPropertyConstraints.Check("Link", value, null, null, null, pattern, null, type);

        Assert.Multiple(() =>
        {
            Assert.That(Check("javascript:x", EditorType.Url), Is.EqualTo(new[]
                { "Link must be a web address (http or https), a path that starts with /, or a mailto: or tel: link." }));
            Assert.That(Check("nobody", EditorType.Email), Is.EqualTo(new[] { "Link must be an email address." }));
            Assert.That(Check("javascript:x", EditorType.Url, "https://.+"), Is.EqualTo(new[] { "Link has an invalid format." }));
            Assert.That(Check("javascript:x", EditorType.Text), Is.Empty);
            Assert.That(Check("/ok", EditorType.Url), Is.Empty);
            Assert.That(Check("a@b.c", EditorType.Email), Is.Empty);
            Assert.That(Check(5, EditorType.Url), Is.Empty);
        });
    }

    [Test]
    public void NullText_Throws()
        => Assert.Multiple(() =>
        {
            Assert.That(() => FormPropertyConstraints.IsUrl(null!), Throws.ArgumentNullException);
            Assert.That(() => FormPropertyConstraints.IsEmail(null!), Throws.ArgumentNullException);
        });
}
