using System.Reflection;

namespace WebWayCMS.Tests;

/// <summary>
/// The test assembly (which may link a module's source files as samples) and the WebWayCMS assemblies it references, so
/// a shared fixture finds the entity configurations and mapping profiles of whichever module is under test.
/// </summary>
internal static class ModuleAssemblies
{
    /// <summary>The package this test project covers: the test assembly's name without <c>.Tests</c>.</summary>
    public static Assembly UnderTest { get; } =
        Assembly.Load(Assembly.GetExecutingAssembly().GetName().Name!.Replace(".Tests", string.Empty, StringComparison.Ordinal));

    public static IReadOnlyList<Assembly> All { get; } =
    [
        Assembly.GetExecutingAssembly(),
        .. Assembly.GetExecutingAssembly().GetReferencedAssemblies()
            .Where(a => a.Name!.StartsWith("WebWayCMS.", StringComparison.Ordinal))
            .Select(Assembly.Load),
    ];
}
