using System.Reflection;

using Microsoft.EntityFrameworkCore;

namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// Applies every <c>IEntityTypeConfiguration&lt;T&gt;</c> of an assembly that belongs to <see cref="ContextType"/>: the
/// ones marked with it (<see cref="CmsEntityContextAttribute"/>), or the unmarked ones for the content context.
/// </summary>
public sealed class AssemblyModelExtension : ICmsModelExtension
{
    private readonly Assembly _assembly;

    public AssemblyModelExtension(Assembly assembly, Type? contextType = null)
    {
        _assembly = assembly ?? throw new ArgumentNullException(nameof(assembly));
        ContextType = contextType ?? typeof(CmsDbContext);
    }

    public Type ContextType { get; }

    public void Configure(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(_assembly, configuration => ContextOf(configuration) == ContextType);

    /// <summary>One extension for each context the assembly's configurations belong to.</summary>
    public static IEnumerable<AssemblyModelExtension> ForEveryContext(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)))
            .Select(ContextOf)
            .Distinct()
            .Select(context => new AssemblyModelExtension(assembly, context));
    }

    private static Type ContextOf(Type configuration)
        => configuration.GetCustomAttribute<CmsEntityContextAttribute>()?.ContextType ?? typeof(CmsDbContext);
}
