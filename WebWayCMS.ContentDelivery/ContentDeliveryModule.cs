using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using WebWayCMS.Caching;
using WebWayCMS.Data.Services.Settings;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.ContentDelivery.ContentDeliveryModule))]

namespace WebWayCMS.ContentDelivery;

/// <summary>The delivery API at <c>/content-api</c>, on every host.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class ContentDeliveryModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(ContentDeliveryModule).Assembly);
        services.Configure<ContentDeliveryOptions>(cms.Configuration.GetSection(ContentDeliveryOptions.SectionName));
        services.AddSiteSettingKey(ContentDeliveryOptions.EnabledKey);
        services.Configure<OutputCacheVaryOptions>(o => o.HeadersByPath[ContentDeliveryController.BasePath] = "Origin");
        services.AddCors();

        services.AddScoped<ContentDeliveryExceptionFilter>();
        services.AddScoped<AnonymousFieldAccess>();
        services.AddScoped<PageDeliveryRules>();
        services.AddScoped<DeliveredFieldReader>();
        services.AddScoped<IContentDeliveryReader, ContentDeliveryReader>();
        services.AddScoped<IPageDeliveryReader, PageDeliveryReader>();
        services.AddContentDeliveryDocument();

        // Before the output cache: a stored answer gets the headers of the origin that asks for it.
        cms.AddPipelineStep(CmsPipelinePosition.BeforeRouting, web => web.UseWhen(
            context => context.Request.Path.StartsWithSegments(ContentDeliveryController.BasePath),
            api =>
            {
                api.UseMiddleware<ContentDeliveryMiddleware>();
                api.UseMiddleware<Microsoft.AspNetCore.Cors.Infrastructure.CorsMiddleware>(
                    ContentDeliveryCors.Policy(web.Services.GetRequiredService<IOptionsMonitor<ContentDeliveryOptions>>()));
            }));
    }
}
