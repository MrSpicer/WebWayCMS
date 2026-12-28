using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Logging.PersonalData;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class TenantLoggingPersonalDataContributorTests
{
    [Test]
    public async Task Erase_DeletesTheTenantsRowsCarryingTheEmail_AndExportsNothing()
    {
        await using var context = TestContexts.Logging(TestContexts.NewDb());
        foreach (var (id, message) in new[] { (1L, "Mail to Person@example.com"), (2L, "Unrelated") })
            context.Set<LogEntryDTO>().Add(new LogEntryDTO { Id = id, TimestampUtc = DateTime.UtcNow, Level = "Error", LevelValue = 4, Message = message });
        await context.SaveChangesAsync();
        var emails = Substitute.For<IUserEmailLookup>();
        emails.FindEmailAsync("u1", Arg.Any<CancellationToken>()).Returns("person@example.com");
        var contributor = new TenantLoggingPersonalDataContributor(context, emails);

        await contributor.EraseAsync("u1");

        Assert.Multiple(async () =>
        {
            Assert.That(context.Set<LogEntryDTO>().Select(r => r.Id), Is.EqualTo(new[] { 2L }));
            Assert.That((contributor.SectionName, contributor.Store), Is.EqualTo(("Logging", PersonalDataStore.Tenant)));
            Assert.That(await contributor.ExportAsync("u1"), Is.Null);
            Assert.That(() => new TenantLoggingPersonalDataContributor(null!), Throws.ArgumentNullException);
        });
    }
}
