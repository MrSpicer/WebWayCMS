using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Consent.Configuration;
using WebWayCMS.Consent.Models;
using WebWayCMS.Cookies;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Consent.ViewComponents;

/// <summary>The cookie consent banner: an ordinary widget the theme can restyle.</summary>
[ContentZoneComponent(
    DisplayName = "Consent Banner",
    Description = "Asks visitors to accept or reject optional cookies.",
    Category = "Consent",
    ConfigurationType = typeof(ConsentBannerConfiguration),
    IconClass = "fa-cookie-bite",
    Order = 1
)]
public class ConsentBannerViewComponent : WidgetViewComponent
{
    private readonly ICookieRegistry? _cookies;
    private readonly ISiteSettings? _settings;

    public ConsentBannerViewComponent(ICookieRegistry? cookies = null, ISiteSettings? settings = null)
    {
        _cookies = cookies;
        _settings = settings;
    }

    public IViewComponentResult Invoke(ConsentBannerConfiguration? config = null)
    {
        config ??= new ConsentBannerConfiguration();
        var version = ConsentSettings.PolicyVersion(_settings);
        return ModeView(config, new ConsentBannerViewModel(version, ConsentSettings.ConfigurationJson(_cookies, version)));
    }
}
