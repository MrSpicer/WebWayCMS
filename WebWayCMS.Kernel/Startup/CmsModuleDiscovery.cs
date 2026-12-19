using System.Reflection;

using Microsoft.AspNetCore.Mvc.ApplicationParts;

namespace WebWayCMS.Startup;

/// <summary>
/// Finds the self-registering modules (<see cref="WebWayCmsModuleAttribute"/>) a host references and configures
/// them on the builder. Candidates are the entry assembly, every already loaded assembly, and every assembly their
/// SDK-generated <see cref="ApplicationPartAttribute"/>s name (a host has one per referenced MVC/Razor assembly,
/// transitive ones included). No package or dependency-model scan is needed.
/// </summary>
internal static class CmsModuleDiscovery
{
    private static readonly Serilog.ILogger Logger = Serilog.Log.ForContext(typeof(CmsModuleDiscovery));

    /// <summary>Configures every module the running app references.</summary>
    internal static void Apply(IWebWayCmsBuilder builder)
        => Apply(builder, CandidateAssemblies(
            Assembly.GetEntryAssembly(), Assembly.Load, AppDomain.CurrentDomain.GetAssemblies()));

    /// <summary>Configures every module the given assemblies declare, dependencies first, else by assembly, then type name.</summary>
    internal static void Apply(IWebWayCmsBuilder builder, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);
        foreach (var module in CmsModuleOrder.Sort(ModuleTypes(assemblies).Select(Create).ToList()))
            builder.AddModule(module);
    }

    /// <summary>
    /// The entry assembly and the <paramref name="loaded"/> ones, each followed by the assemblies it names as
    /// application parts (loaded with <paramref name="load"/>; one that fails to load is logged and skipped), distinct.
    /// The entry assembly alone is not enough: under <c>dotnet ef</c> or a test runner it is the tool, and the host is
    /// only one of the loaded assemblies.
    /// </summary>
    internal static IReadOnlyList<Assembly> CandidateAssemblies(
        Assembly? entry, Func<AssemblyName, Assembly> load, IEnumerable<Assembly> loaded)
    {
        var candidates = new List<Assembly>();
        var requested = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assembly in entry == null ? loaded : loaded.Prepend(entry))
        {
            candidates.Add(assembly);
            foreach (var part in PartNames(assembly).Where(requested.Add))
            {
                try
                {
                    candidates.Add(load(new AssemblyName(part)));
                }
                catch (Exception ex)
                {
                    Logger.Warning(ex, "Could not load application part {Assembly} while looking for WebWayCMS modules", part);
                }
            }
        }

        return candidates.Distinct().ToList();
    }

    private static IReadOnlyList<string> PartNames(Assembly assembly)
    {
        try
        {
            return assembly.GetCustomAttributes<ApplicationPartAttribute>().Select(a => a.AssemblyName).ToList();
        }
        catch (Exception ex)
        {
            Logger.Debug(ex, "Skipped the application parts of {Assembly} while looking for WebWayCMS modules", assembly.FullName);
            return [];
        }
    }

    /// <summary>The distinct module types the assemblies declare, ordered by assembly name then type name.</summary>
    internal static IReadOnlyList<Type> ModuleTypes(IEnumerable<Assembly> assemblies)
        => assemblies
            .Distinct()
            .OrderBy(a => a.FullName, StringComparer.Ordinal)
            .SelectMany(a => DeclaredModules(a).OrderBy(t => t.FullName, StringComparer.Ordinal))
            .Distinct()
            .ToList();

    /// <summary>Instantiates a declared module type; one that is not a usable module fails startup.</summary>
    internal static IWebWayCmsModule Create(Type moduleType)
    {
        if (!typeof(IWebWayCmsModule).IsAssignableFrom(moduleType) || moduleType.IsAbstract)
            throw new InvalidOperationException(
                $"WebWayCMS module '{moduleType.FullName}' must be a concrete class implementing {nameof(IWebWayCmsModule)}.");
        if (moduleType.GetConstructor(Type.EmptyTypes) == null)
            throw new InvalidOperationException(
                $"WebWayCMS module '{moduleType.FullName}' must have a public parameterless constructor.");

        return (IWebWayCmsModule)Activator.CreateInstance(moduleType)!;
    }

    private static IEnumerable<Type> DeclaredModules(Assembly assembly)
    {
        try
        {
            return assembly.GetCustomAttributes<WebWayCmsModuleAttribute>().Select(a => a.ModuleType).ToList();
        }
        catch (Exception ex)
        {
            // An assembly whose attributes cannot be read (e.g. a missing dependency) declares no module.
            Logger.Debug(ex, "Skipped {Assembly} while looking for WebWayCMS modules", assembly.FullName);
            return [];
        }
    }
}
