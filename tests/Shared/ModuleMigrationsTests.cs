using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

using NUnit.Framework;

namespace WebWayCMS.Tests;

/// <summary>The migrations contexts of the module under test, built as <c>dotnet ef</c> builds them.</summary>
[TestFixture]
public class ModuleMigrationsTests
{
    private static IEnumerable<TestCaseData> Factories()
        => ModuleAssemblies.UnderTest.GetTypes()
            .Where(t => t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDesignTimeDbContextFactory<>)))
            .Select(t => new TestCaseData(t).SetArgDisplayNames(t.Name));

    [TestCaseSource(nameof(Factories))]
    public void Context_MigratesTablesOfItsOwn(Type factory)
    {
        using var context = (DbContext)factory.GetMethod("CreateDbContext")!
            .Invoke(Activator.CreateInstance(factory), [Array.Empty<string>()])!;

        var own = context.GetService<IDesignTimeModel>().Model.GetEntityTypes().Where(t => !t.IsTableExcludedFromMigrations()).ToList();

        Assert.That(own, Is.Not.Empty);
    }
}
