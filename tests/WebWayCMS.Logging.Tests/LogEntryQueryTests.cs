using NUnit.Framework;

using WebWayCMS.Data.Services.Logging;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class LogEntryQueryTests
{
    [Test]
    public void Defaults_TakeIsDefault() =>
        Assert.That(new LogEntryQuery().Take, Is.EqualTo(LogEntryQuery.DefaultTake));

    [TestCase(-5, 0)]
    [TestCase(0, 0)]
    [TestCase(7, 7)]
    public void Normalized_Skip_NeverNegative(int skip, int expected) =>
        Assert.That(new LogEntryQuery { Skip = skip }.Normalized().Skip, Is.EqualTo(expected));

    [TestCase(0, LogEntryQuery.DefaultTake)]
    [TestCase(-1, LogEntryQuery.DefaultTake)]
    [TestCase(10, 10)]
    [TestCase(5000, LogEntryQuery.MaxTake)]
    public void Normalized_Take_DefaultedAndClamped(int take, int expected) =>
        Assert.That(new LogEntryQuery { Take = take }.Normalized().Take, Is.EqualTo(expected));

    [Test]
    public void Normalized_TextFilters_TrimmedOrDropped()
    {
        var blank = new LogEntryQuery { Text = "  ", Category = "" }.Normalized();
        var set = new LogEntryQuery { Text = " a ", Category = " b " }.Normalized();
        Assert.Multiple(() =>
        {
            Assert.That(blank.Text, Is.Null);
            Assert.That(blank.Category, Is.Null);
            Assert.That(set.Text, Is.EqualTo("a"));
            Assert.That(set.Category, Is.EqualTo("b"));
        });
    }
}
