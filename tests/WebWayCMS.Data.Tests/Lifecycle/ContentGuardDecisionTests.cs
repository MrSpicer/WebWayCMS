using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;

namespace WebWayCMS.Data.Tests.Lifecycle;

[TestFixture]
public class ContentGuardDecisionTests
{
    [Test]
    public void AllowAndDeny_CarryTheOutcomeAndReason()
        => Assert.Multiple(() =>
        {
            Assert.That(ContentGuardDecision.Allow, Is.EqualTo(new ContentGuardDecision(true, null)));
            Assert.That(ContentGuardDecision.Deny("why"), Is.EqualTo(new ContentGuardDecision(false, "why")));
        });
}
