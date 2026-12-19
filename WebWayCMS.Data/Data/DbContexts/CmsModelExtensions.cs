namespace WebWayCMS.Data.DbContexts;

/// <summary>Picks a context's own extensions out of all the registered ones.</summary>
public static class CmsModelExtensions
{
    public static IReadOnlyList<ICmsModelExtension> For<TContext>(IEnumerable<ICmsModelExtension>? extensions)
        => extensions?.Where(e => e.ContextType == typeof(TContext)).ToArray() ?? [];

    public static IReadOnlyList<Type> TypesOf(IReadOnlyList<ICmsModelExtension> extensions)
        => extensions.Select(e => e.GetType()).ToArray();
}
