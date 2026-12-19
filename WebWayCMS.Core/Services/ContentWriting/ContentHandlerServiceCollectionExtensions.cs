using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Controllers.Admin.Handlers;

namespace WebWayCMS.Services.ContentWriting;

/// <summary>Registers a content type's handlers; a module or host calls these for its own types.</summary>
public static class ContentHandlerServiceCollectionExtensions
{
    /// <summary>
    /// Registers a content type's write handler, as itself and for <see cref="IContentWriteHandlerRegistry"/>: what
    /// the seeder, scheduled publishing and the relation engine write through. Both host kinds may register it.
    /// </summary>
    public static IServiceCollection AddContentWriteHandler<THandler>(this IServiceCollection services)
        where THandler : class, IContentWriteHandler
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<THandler>();
        return services.AddScoped<IContentWriteHandler>(sp => sp.GetRequiredService<THandler>());
    }

    /// <summary>
    /// Registers a content type's admin handler, as itself and for <see cref="IAdminHandlerRegistry"/>: its admin
    /// screens and MCP tools. Admin hosts only.
    /// </summary>
    public static IServiceCollection AddAdminCrudHandler<THandler>(this IServiceCollection services)
        where THandler : class, IAdminCrudHandler
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<THandler>();
        return services.AddScoped<IAdminCrudHandler>(sp => sp.GetRequiredService<THandler>());
    }
}
