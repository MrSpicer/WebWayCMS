using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Variants;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class VariantItemStatesTests
{
    private static ContentVariantSummary Variant(string culture, string segment, bool live, bool draft)
        => new(culture, segment, live, draft, 1);

    [TestCase(true, true, "Live · Draft")]
    [TestCase(true, false, "Live")]
    [TestCase(false, true, "Draft")]
    public void Of_Version_NamesItsState(bool live, bool draft, string expected)
        => Assert.That(VariantItemStates.Of(Variant("", "", live, draft), "x"), Is.EqualTo(expected));

    [Test]
    public void Of_NoVersion_ReturnsTheMissingText()
        => Assert.That(VariantItemStates.Of(null, "Not translated"), Is.EqualTo("Not translated"));

    [TestCase("Live", "is-live")]
    [TestCase("Live · Draft", "is-changed")]
    [TestCase("Draft", "is-draft")]
    [TestCase("No version", "is-missing")]
    public void DotClass_State_HasItsOwnClass(string state, string expected)
        => Assert.That(VariantItemStates.DotClass(state), Is.EqualTo(expected));

    [Test]
    public async Task SegmentsAsync_ReturnsTheSelectedCulturesSegments()
    {
        var id = Guid.NewGuid();
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.GetVariantsAsync(id, Arg.Any<CancellationToken>()).Returns(
        [
            Variant("", "", true, false),
            Variant("", "seg", true, false),
            Variant("fr", "", false, true),
            Variant("fr", "seg", true, true),
        ]);
        var registry = Substitute.For<IAdminHandlerRegistry>();
        registry.GetHandler("pages").Returns(handler);
        var scope = new ContentVariantScope();
        var services = new ServiceCollection().AddSingleton(registry).AddSingleton<IContentVariantScope>(scope).BuildServiceProvider();

        using (scope.Use(new ContentVariant("fr", string.Empty)))
        {
            Assert.That(await VariantItemStates.SegmentsAsync(services, "pages", id), Is.EqualTo(new Dictionary<string, string>
            {
                [""] = "Draft",
                ["seg"] = "Live · Draft",
            }));
        }
    }

    [Test]
    public async Task SegmentsAsync_WithoutAHandler_IsEmpty()
        => Assert.That(await VariantItemStates.SegmentsAsync(new ServiceCollection().BuildServiceProvider(), "pages", Guid.NewGuid()), Is.Empty);
}
