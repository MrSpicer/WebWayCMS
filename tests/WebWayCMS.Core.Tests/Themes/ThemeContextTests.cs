using NUnit.Framework;

using WebWayCMS.Services.Themes;

namespace WebWayCMS.Core.Tests.Themes;

[TestFixture]
public class ThemeContextTests
{
    [Test]
    public void Use_SetsAndRestoresNestedAndBlankScopes()
    {
        var context = new ThemeContext();
        Assert.That(context.Current, Is.Null);

        using (context.Use("Acme"))
        {
            Assert.Multiple(() =>
            {
                Assert.That(context.Current, Is.EqualTo("Acme"));
                Assert.That(ThemeContext.Ambient, Is.EqualTo("Acme"));
            });

            using (context.Use("Other"))
                Assert.That(context.Current, Is.EqualTo("Other"));

            using (context.Use(""))
                Assert.That(context.Current, Is.Null);

            Assert.That(context.Current, Is.EqualTo("Acme"));
        }

        Assert.That(context.Current, Is.Null);
    }
}
