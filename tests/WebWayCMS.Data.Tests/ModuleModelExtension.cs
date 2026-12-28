using System.Reflection;

using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Tests;

namespace WebWayCMS.Data.Tests;

/// <summary>Adds the entity configurations of the module under test (or the linked samples) to a context, as a host does.</summary>
internal sealed class ModuleModelExtension(Type contextType) : ICmsModelExtension
{
    public static readonly ICmsModelExtension[] Content = [new ModuleModelExtension(typeof(CmsDbContext))];

    public Type ContextType { get; } = contextType;

    public void Configure(ModelBuilder modelBuilder)
    {
        // The context applies its own assembly's unmarked configurations itself; the marked ones come from outside, as in a host.
        foreach (var assembly in ModuleAssemblies.All)
            modelBuilder.ApplyConfigurationsFromAssembly(assembly, t => t.Namespace == "WebWayCMS.Data.EntityConfiguration"
                && (assembly != ContextType.Assembly || t.IsDefined(typeof(CmsEntityContextAttribute), false))
                && (t.GetCustomAttribute<CmsEntityContextAttribute>()?.ContextType ?? typeof(CmsDbContext)) == ContextType);
    }
}
