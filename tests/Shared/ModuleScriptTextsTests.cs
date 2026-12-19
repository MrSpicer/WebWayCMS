using NUnit.Framework;

namespace WebWayCMS.Tests;

/// <summary>The script text lists of the module under test.</summary>
[TestFixture]
public class ModuleScriptTextsTests
{
    private static IEnumerable<TestCaseData> Lists()
        => ModuleAssemblies.UnderTest.GetTypes()
            .Where(t => t.IsClass && t.Name.EndsWith("ScriptTexts", StringComparison.Ordinal) && t.GetProperty("Keys", typeof(IReadOnlyList<string>)) != null)
            .Select(t => new TestCaseData(t).SetArgDisplayNames(t.Name));

    [TestCaseSource(nameof(Lists))]
    public void Keys_AreDistinctTexts(Type list)
    {
        var keys = (IReadOnlyList<string>)list.GetProperty("Keys")!.GetValue(null)!;

        Assert.That(keys, Is.Not.Empty.And.Unique.And.All.Not.Empty);
    }
}
