using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Options;

namespace WebWayCMS.ContentDelivery;

/// <summary>Who may read the API in a browser: the listed origins, with GET, and never with credentials.</summary>
internal static class ContentDeliveryCors
{
    public static CorsPolicy Policy(IOptionsMonitor<ContentDeliveryOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new CorsPolicyBuilder()
            .SetIsOriginAllowed(origin => options.CurrentValue.Allows(origin))
            .WithMethods("GET")
            .Build();
    }
}
