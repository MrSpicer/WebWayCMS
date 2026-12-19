namespace WebWayCMS.Data.DbContexts;

/// <summary>A context whose model depends on the <see cref="ICmsModelExtension"/>s it was given.</summary>
internal interface IExtensibleDbContext
{
    /// <summary>The types of its extensions, in order: part of EF's model cache key.</summary>
    IReadOnlyList<Type> ModelExtensionTypes { get; }
}
