using Microsoft.AspNetCore.Mvc;

using WebWayCMS.Attributes;
using WebWayCMS.Consent.Configuration;
using WebWayCMS.Consent.Models;
using WebWayCMS.Cookies;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.ViewComponents;

namespace WebWayCMS.Consent.ViewComponents;

/// <summary>The cookie list for a privacy page: an ordinary widget the theme can restyle.</summary>
[ContentZoneComponent(
    DisplayName = "Cookie List",
    Description = "Lists the first-party cookies the site declares, with their purpose, lifetime and category.",
    Category = "Consent",
    ConfigurationType = typeof(CookieListConfiguration),
    IconClass = "fa-list",
    Order = 2
)]
public class CookieListViewComponent : WidgetViewComponent
{
    private readonly ICookieRegistry? _cookies;
    private readonly ISiteSettings? _settings;

    public CookieListViewComponent(ICookieRegistry? cookies = null, ISiteSettings? settings = null)
    {
        _cookies = cookies;
        _settings = settings;
    }

    public IViewComponentResult Invoke(CookieListConfiguration? config = null)
    {
        config ??= new CookieListConfiguration();
        var version = ConsentSettings.PolicyVersion(_settings);
        return ModeView(config, new CookieListViewModel(
            _cookies?.Cookies ?? [], version, ConsentSettings.ConfigurationJson(_cookies, version)));
    }
}
