namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// Names the context an <c>IEntityTypeConfiguration&lt;T&gt;</c> belongs to, when that is not the content context
/// (<see cref="CmsDbContext"/>). <see cref="AssemblyModelExtension"/> applies it to that context only.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class CmsEntityContextAttribute : Attribute
{
    public CmsEntityContextAttribute(Type contextType)
    {
        ContextType = contextType ?? throw new ArgumentNullException(nameof(contextType));
    }

    public Type ContextType { get; }
}
