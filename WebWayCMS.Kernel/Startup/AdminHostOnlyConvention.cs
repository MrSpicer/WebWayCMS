using Microsoft.AspNetCore.Mvc.ApplicationModels;

using WebWayCMS.Controllers;

namespace WebWayCMS.Startup;

/// <summary>Leaves out the controllers marked <see cref="AdminHostOnlyAttribute"/>. Registered on hosts without the admin.</summary>
internal sealed class AdminHostOnlyConvention : IApplicationModelConvention
{
    public void Apply(ApplicationModel application)
    {
        ArgumentNullException.ThrowIfNull(application);
        foreach (var controller in application.Controllers.Where(c => c.Attributes.OfType<AdminHostOnlyAttribute>().Any()).ToList())
            application.Controllers.Remove(controller);
    }
}
