using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Core.Tests.RecycleBin;

[TestFixture]
public class RecycleBinRetentionRuleTests
{
    [Test]
    public async Task RunAsync_EmptiesWhatWasDeletedBeforeTheCutoff_InEachSite()
    {
        var bin = Substitute.For<IRecycleBinService>();
        var cutoff = new DateTime(2026, 11, 22, 0, 0, 0, DateTimeKind.Utc);
        bin.EmptyAsync(cutoff, Arg.Any<CancellationToken>()).Returns((3, 1));
        using var services = new ServiceCollection().AddSingleton(bin).BuildServiceProvider();
        var rule = new RecycleBinRetentionRule();

        Assert.Multiple(async () =>
        {
            Assert.That(await rule.RunAsync(services, cutoff), Is.EqualTo(3));
            Assert.That((rule.Key, rule.DefaultDays, rule.PerSite), Is.EqualTo(("RecycleBin", 30, true)));
            Assert.That(() => rule.RunAsync(null!, cutoff), Throws.ArgumentNullException);
        });
    }
}
