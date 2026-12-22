using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Review;
using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Data.Tests.Review;

[TestFixture]
public class ContentReviewPolicyTests
{
    private static ContentReviewPolicy With(string? value)
    {
        var settings = Substitute.For<ISiteSettings>();
        settings.Get(ContentReviewPolicy.SettingKey).Returns(value);
        return new ContentReviewPolicy(settings);
    }

    [Test]
    public void RequiresApproval_AListedType_IgnoringCaseAndSpaces()
        => Assert.Multiple(() =>
        {
            var policy = With(" pages , Articles,,");
            Assert.That(policy.RequiresApproval("pages"), Is.True);
            Assert.That(policy.RequiresApproval("articles"), Is.True);
            Assert.That(policy.RequiresApproval("faqs"), Is.False);
        });

    [Test]
    public void RequiresApproval_NoSettingOrNoSettings_NeedsNone()
        => Assert.Multiple(() =>
        {
            Assert.That(With(null).RequiresApproval("pages"), Is.False);
            Assert.That(new ContentReviewPolicy().RequiresApproval("pages"), Is.False);
        });

    [Test]
    public void RequiresApproval_NoType_Throws()
        => Assert.That(() => With("pages").RequiresApproval(" "), Throws.ArgumentException);

    [Test]
    public void SettingKey_IsASiteSetting()
        => Assert.That(SiteSettingKeys.IsAllowed(ContentReviewPolicy.SettingKey), Is.True);
}
