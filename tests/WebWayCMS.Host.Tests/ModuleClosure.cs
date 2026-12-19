using System.Reflection;

using WebWayCMS.Startup;

namespace WebWayCMS.Host.Tests;

/// <summary>Which CMS assemblies come along when a host references one.</summary>
internal static class ModuleClosure
{
    /// <summary>The assembly and every CMS assembly it references, directly or not: installed whenever it is.</summary>
    internal static HashSet<Assembly> Of(Assembly assembly)
    {
        var found = new HashSet<Assembly> { assembly };
        var open = new Queue<Assembly>(found);
        while (open.TryDequeue(out var next))
        {
            foreach (var name in next.GetReferencedAssemblies().Where(n => n.Name!.StartsWith("WebWayCMS.", StringComparison.Ordinal)))
            {
                var referenced = Assembly.Load(name);
                if (found.Add(referenced))
                    open.Enqueue(referenced);
            }
        }
        return found;
    }

    /// <summary>The assembly of every module the metapackage brings.</summary>
    internal static IReadOnlyList<Assembly> AllModules { get; } = CmsModuleDiscovery
        .ModuleTypes(Directory.GetFiles(AppContext.BaseDirectory, "WebWayCMS.*.dll")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => !n!.EndsWith(".Tests", StringComparison.Ordinal))
            .Select(n => Assembly.Load(n!)))
        .Select(t => t.Assembly)
        .Distinct()
        .ToList();
}
