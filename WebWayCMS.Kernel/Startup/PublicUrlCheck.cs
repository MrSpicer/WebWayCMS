using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Hosting;

namespace WebWayCMS.Startup;

/// <summary>
/// Once the sites are known: outside Development, stops a host that has no address for the links it sends. That is
/// <see cref="PublicUrlOptions.BaseUrl"/>, or the default site's own setting or host name. Only the default site is asked: every
/// other one is reached by a host name it has. When the sites can't be read yet the host starts, and
/// <see cref="PublicUrlBuilder"/> still never uses the request's host.
/// </summary>
internal static class PublicUrlCheck
{
    internal static void Run(IServiceProvider services)
    {
        if (services.GetRequiredService<IOptions<PublicUrlOptions>>().Value
            .IsValid(services.GetRequiredService<IHostEnvironment>().IsDevelopment()))
            return;

        var logger = Log.ForContext(typeof(PublicUrlCheck));
        try
        {
            var sites = services.GetRequiredService<ISiteRegistry>();
            if (sites.DefaultSiteId is not { } siteId)
            {
                logger.Warning("No 'PublicUrl:BaseUrl' is set, and there is no site yet to take an address from.");
                return;
            }
            if (!string.IsNullOrEmpty(sites.PrimaryHostname(siteId)))
                return;

            using var site = new SiteScope().Use(siteId);
            using var scope = services.CreateScope();
            var own = new PublicUrlOptions { BaseUrl = scope.ServiceProvider.GetRequiredService<ISiteSettings>().Get("PublicUrl:BaseUrl") };
            if (own.NormalizedBaseUrl() != null)
                return;
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "No 'PublicUrl:BaseUrl' is set, and the default site's address could not be read.");
            return;
        }
        throw new InvalidOperationException(PublicUrlOptions.ValidationMessage);
    }
}
