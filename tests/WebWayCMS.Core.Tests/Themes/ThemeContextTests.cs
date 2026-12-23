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
                Assert.That(context.IsPageSpecific, Is.False);
            });

            using (context.UseForPage("Other"))
            {
                Assert.That(context.IsPageSpecific, Is.True);
                Assert.That(context.Current, Is.EqualTo("Other"));
            }

            Assert.That(context.IsPageSpecific, Is.False);
            using (context.Use(""))
                Assert.That(context.Current, Is.Null);

            Assert.That(context.Current, Is.EqualTo("Acme"));
        }

        Assert.Multiple(() =>
        {
            Assert.That(context.Current, Is.Null);
            Assert.That(ThemeContext.Ambient, Is.Null);
            Assert.That(context.IsPageSpecific, Is.False);
        });
    }
}
