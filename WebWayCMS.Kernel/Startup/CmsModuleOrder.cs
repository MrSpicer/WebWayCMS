namespace WebWayCMS.Startup;

/// <summary>
/// Puts modules in dependency order, so that everything that follows registration order (migrations, boot steps,
/// pipeline steps) runs a module after the ones it builds on.
/// </summary>
internal static class CmsModuleOrder
{
    /// <summary>
    /// The modules with each one after the modules it depends on; otherwise the given order is kept. A dependency
    /// that is not in the list is left for <see cref="WebWayCmsBuilder.AddModule(IWebWayCmsModule)"/> to report, since
    /// the host may add it. A cycle throws, naming it.
    /// </summary>
    internal static IReadOnlyList<IWebWayCmsModule> Sort(IReadOnlyList<IWebWayCmsModule> modules)
    {
        var byType = modules.ToDictionary(m => m.GetType());
        var sorted = new List<IWebWayCmsModule>(modules.Count);
        var done = new HashSet<Type>();
        var path = new List<Type>();

        foreach (var module in modules)
            Visit(module);
        return sorted;

        void Visit(IWebWayCmsModule module)
        {
            var type = module.GetType();
            if (done.Contains(type))
                return;

            var start = path.IndexOf(type);
            if (start >= 0)
                throw new InvalidOperationException(
                    "WebWayCMS modules depend on each other in a cycle: "
                    + string.Join(" → ", path.Skip(start).Append(type).Select(t => t.FullName)) + ".");

            path.Add(type);
            foreach (var dependency in module.DependsOn)
            {
                if (byType.TryGetValue(dependency, out var other))
                    Visit(other);
            }
            path.RemoveAt(path.Count - 1);

            done.Add(type);
            sorted.Add(module);
        }
    }
}
