using System.Diagnostics.CodeAnalysis;

using WebWayCMS.Cookies;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Startup;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Consent.ConsentModule))]

namespace WebWayCMS.Consent;

/// <summary>Cookie consent: the cookie registry's declarations, the banner and cookie-list widgets, and the browser gate.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class ConsentModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        cms.AddApplicationAssembly(typeof(ConsentModule).Assembly);
        cms.Services.AddSiteSettingKey(ConsentSettings.PolicyVersionKey);
        cms.AddCookie(new CookieDeclaration(
            ConsentSettings.CookieName, "Stores your cookie choices.", TimeSpan.FromDays(365), CookieCategory.Necessary));
    }
}
