using Microsoft.AspNetCore.Builder;

using WebWayCMS.Startup;

namespace WebWayCMS;

public static class WebWayCmsApplicationBuilderExtensions
{
    /// <summary>
    /// Prepares the database (migrations, the default site, the code-declared registrations and the content seed of
    /// every installed module) and configures the request pipeline.
    /// </summary>
    public static WebApplication UseWebWayCmsRendering(this WebApplication app, bool throwOnError = true)
        => CmsHostSetup.UseCms(app, throwOnError);
}
