using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace WebWayCMS.Admin.Slots;

/// <summary>Registers what a module adds to the shared admin screens.</summary>
public static class AdminSlotServiceCollectionExtensions
{
    /// <summary>Renders <typeparamref name="TComponent"/> in <paramref name="slot"/>, after the ones registered before it.</summary>
    public static IServiceCollection AddAdminSlot<TComponent>(this IServiceCollection services, AdminSlot slot)
        where TComponent : ViewComponent
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddSingleton(new AdminSlotContribution(slot, typeof(TComponent)));
    }
}
