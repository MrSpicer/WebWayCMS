using Microsoft.EntityFrameworkCore;

namespace WebWayCMS.Data.DbContexts;

/// <summary>
/// Applies an arbitrary <see cref="Action{T}"/> against the model builder.
/// </summary>
public sealed class DelegateModelExtension : ICmsModelExtension
{
    private readonly Action<ModelBuilder> _configure;

    public DelegateModelExtension(Action<ModelBuilder> configure, Type? contextType = null)
    {
        _configure = configure ?? throw new ArgumentNullException(nameof(configure));
        ContextType = contextType ?? typeof(CmsDbContext);
    }

    public Type ContextType { get; }

    public void Configure(ModelBuilder modelBuilder) => _configure(modelBuilder);
}
