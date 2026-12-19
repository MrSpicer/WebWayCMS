using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using WebWayCMS.Forms.Localization;
using WebWayCMS.Localization;

namespace WebWayCMS.Startup;

/// <summary>
/// View localization (both modes): <c>AddLocalization</c> with the conventional <c>Resources</c> path, and
/// <c>UseRequestLocalization</c> fed by the app's cultures. <see cref="CmsRouteCultureProvider"/> decides the
/// culture and registers it with <see cref="RequestLocalizationOptions.SupportedCultures"/> (the middleware would
/// otherwise discard it, since the lists default to the server's culture); it only ever picks the site's default or
/// an enabled culture, and an admin request uses the neutral culture. A host adds its own providers after this.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class CmsLocalizationRegistration
{
    internal static void ConfigureLocalization(IServiceCollection services)
    {
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        // IViewLocalizer comes from MVC's view localization, not AddLocalization; the CMS's public views use it.
        // The packages' shared string resources, behind each package's CmsViewLocalizer<TPackage> and the
        // models' [Display] names and validation messages.
        var text = CmsTextLocalizer.Shared;
        services.AddMvcCore().AddViewLocalization().AddDataAnnotationsLocalization(options =>
            options.DataAnnotationLocalizerProvider = (type, _) => new CmsStringLocalizer(type.Assembly, text));
        services.TryAddSingleton<ICmsTextLocalizer>(text);
        // Validation attributes without a message get their English text explicitly, so it is translated too.
        services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options =>
            options.ModelMetadataDetailsProviders.Add(new CmsValidationMessageProvider()));
        services.TryAddTransient(typeof(CmsViewLocalizer<>));

        services.Configure<RequestLocalizationOptions>(options =>
        {
            // The neutral culture is the admin fallback and the platform default. A host may override it.
            options.DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture);

            // Content and view language must agree, so drop the framework providers that would otherwise let a
            // query string or the browser override the culture the route transformer found. A host's own
            // providers (added through Configure after the CMS's) are kept.
            for (var i = options.RequestCultureProviders.Count - 1; i >= 0; i--)
            {
                if (options.RequestCultureProviders[i] is QueryStringRequestCultureProvider
                    or CookieRequestCultureProvider
                    or AcceptLanguageHeaderRequestCultureProvider)
                {
                    options.RequestCultureProviders.RemoveAt(i);
                }
            }

            if (!options.RequestCultureProviders.OfType<CmsRouteCultureProvider>().Any())
                options.RequestCultureProviders.Insert(0, new CmsRouteCultureProvider { Options = options });
        });
    }
}
