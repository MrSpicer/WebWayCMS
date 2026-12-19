namespace WebWayCMS.Data.DbContexts;

/// <summary>Picks a context's own extensions out of all the registered ones.</summary>
internal static class CmsModelExtensions
{
    internal static IReadOnlyList<ICmsModelExtension> For<TContext>(IEnumerable<ICmsModelExtension>? extensions)
        => extensions?.Where(e => e.ContextType == typeof(TContext)).ToArray() ?? [];

    internal static IReadOnlyList<Type> TypesOf(IReadOnlyList<ICmsModelExtension> extensions)
        => extensions.Select(e => e.GetType()).ToArray();
}
