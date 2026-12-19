using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class TempDataFlashTests
{
    [TestCase(true, FlashKeys.Success)]
    [TestCase(false, FlashKeys.Error)]
    public void Flash_SetsTheMessageOfTheOutcome(bool success, string key)
    {
        var tempData = new TempDataDictionary(new DefaultHttpContext(), Substitute.For<ITempDataProvider>());

        tempData.Flash(success, "message");

        Assert.That(tempData, Is.EquivalentTo(new Dictionary<string, object?> { [key] = "message" }));
    }
}
