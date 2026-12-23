using NUnit.Framework;

using ThemeFixture;

using WebWayCMS.Data.Services.Themes;

namespace WebWayCMS.Kernel.Tests.Themes;

[TestFixture]
public class WebWayCmsBuilderThemeTests
{
    private static WebWayCmsBuilder Builder() => new(new Microsoft.Extensions.DependencyInjection.ServiceCollection(),
        new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());

    [Test]
    public void AddTheme_Null_Throws()
    {
        Assert.That(() => Builder().AddTheme(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void AddTheme_RegistersOnceAndReadsTheManifest()
    {
        var builder = Builder();
        builder.AddTheme(FixtureMarker.Assembly);
        builder.AddTheme(FixtureMarker.Assembly);

        Assert.Multiple(() =>
        {
            Assert.That(builder.Themes, Has.Count.EqualTo(1));
            Assert.That(builder.Themes[0].Name, Is.EqualTo("TestTheme"));
            Assert.That(builder.ThemeAssemblies, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void AddThemeCore_DuplicateName_ThrowsAndNullArgumentsThrow()
    {
        var builder = Builder();
        var theme = new InstalledTheme(new ThemeManifest { Name = "Same", Supports = ["public"] }, "A");
        builder.AddThemeCore(FixtureMarker.Assembly, theme);

        Assert.Multiple(() =>
        {
            Assert.That(() => builder.AddThemeCore(null!, theme), Throws.ArgumentNullException);
            Assert.That(() => builder.AddThemeCore(FixtureMarker.Assembly, null!), Throws.ArgumentNullException);
            Assert.That(() => builder.AddThemeCore(typeof(string).Assembly,
                new InstalledTheme(new ThemeManifest { Name = "same", Supports = ["public"] }, "B")),
                Throws.InvalidOperationException.With.Message.Contains("already registered"));
        });
        Assert.That(builder.Themes, Has.Count.EqualTo(1));
    }
}
