using NUnit.Framework;

using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class VariantRowLabelsTests
{
    [Test]
    public void FallbackSuffix_DraftInTheSelectedVariant_IsEmpty()
        => Assert.That(VariantRowLabels.FallbackSuffix(new ContentVariant("fr", ""), new ContentVariant("fr", "")), Is.Empty);

    [Test]
    public void FallbackSuffix_DefaultDraftInATranslation_SaysNotTranslated()
        => Assert.That(VariantRowLabels.FallbackSuffix(ContentVariant.Default, new ContentVariant("fr", "")),
            Is.EqualTo(" — Not translated"));

    [Test]
    public void FallbackSuffix_AnotherCulturesDraft_SaysShowingIt()
        => Assert.That(VariantRowLabels.FallbackSuffix(new ContentVariant("fr", ""), new ContentVariant("fr-ca", "")),
            Is.EqualTo(" — Showing fr"));

    [Test]
    public void FallbackSuffix_FrenchAdmin_IsTranslated()
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("fr");
        try
        {
            Assert.Multiple(() =>
            {
                Assert.That(VariantRowLabels.FallbackSuffix(ContentVariant.Default, new ContentVariant("fr", "")),
                    Is.EqualTo(" — Non traduit"));
                Assert.That(VariantRowLabels.FallbackSuffix(new ContentVariant("es", ""), new ContentVariant("es", "vip")),
                    Is.EqualTo(" — Affiche es"));
            });
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }
}
