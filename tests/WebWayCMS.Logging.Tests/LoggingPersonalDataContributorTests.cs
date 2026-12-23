using Microsoft.EntityFrameworkCore;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Logging.PersonalData;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class LoggingPersonalDataContributorTests
{
    private string _db = null!;
    private LoggingDbContext _ctx = null!;
    private IUserEmailLookup _emails = null!;
    private LoggingPersonalDataContributor _contributor = null!;

    [SetUp]
    public void SetUp()
    {
        _db = TestContexts.NewDb();
        _ctx = TestContexts.Logging(_db);
        _emails = Substitute.For<IUserEmailLookup>();
        _contributor = new LoggingPersonalDataContributor(_ctx, _emails);
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static LogEntryDTO Row(long id, string message = "nothing", string? template = null, string? exception = null,
        string? requestPath = null, string? properties = null)
        => new()
        {
            Id = id,
            TimestampUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            Level = "Error",
            LevelValue = 4,
            Message = message,
            MessageTemplate = template,
            Exception = exception,
            RequestPath = requestPath,
            PropertiesJson = properties,
        };

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.That(() => new LoggingPersonalDataContributor(null!, _emails), Throws.ArgumentNullException);
        Assert.That(() => new LoggingPersonalDataContributor(_ctx, null!), Throws.Nothing);
    }

    [Test]
    public async Task Export_IsEmpty_AndPropertiesAreLoggingAndCatalog()
    {
        var export = await _contributor.ExportAsync("u1") as string[];
        Assert.Multiple(() =>
        {
            Assert.That(_contributor.SectionName, Is.EqualTo("Logging"));
            Assert.That(_contributor.Store, Is.EqualTo(PersonalDataStore.Catalog));
            Assert.That(export, Is.Empty);
        });
    }

    [Test]
    public async Task Erase_BlankIdWithoutLookupOrEmail_DoesNothing()
    {
        await new LoggingPersonalDataContributor(_ctx).EraseAsync("u1");
        await _contributor.EraseAsync(" ");
        _emails.FindEmailAsync("u1", Arg.Any<CancellationToken>()).Returns(Task.FromResult<string?>(null));
        await _contributor.EraseAsync("u1");
        _emails.FindEmailAsync("u2", Arg.Any<CancellationToken>()).Returns(Task.FromResult<string?>(" "));
        await _contributor.EraseAsync("u2");
        Assert.That(_ctx.Set<LogEntryDTO>().Count(), Is.Zero);
    }

    [Test]
    public async Task Erase_DeletesEveryRowCarryingTheEmail()
    {
        _ctx.Set<LogEntryDTO>().AddRange(
            Row(1, "Login failed for person@example.com", "person@example.com", "boom person@example.com", "/Identity/person@example.com", "{\"user\":\"person@example.com\"}"),
            Row(2, "Message names person@example.com"),
            Row(3, "Template", template: "Email person@example.com"),
            Row(4, "Exception", exception: "E person@example.com"),
            Row(5, "Path", requestPath: "/x/person@example.com"),
            Row(6, "Properties", properties: "{\"person@example.com\":1}"),
            Row(7, "Unrelated", "other", "other", "/other", "{\"a\":1}"));
        await _ctx.SaveChangesAsync();
        _emails.FindEmailAsync("u1", Arg.Any<CancellationToken>()).Returns("person@example.com");

        await _contributor.EraseAsync("u1");

        Assert.Multiple(() =>
        {
            Assert.That(_ctx.Set<LogEntryDTO>().Select(r => r.Id).ToList(), Is.EqualTo(new long[] { 7 }));
        });
    }
}
