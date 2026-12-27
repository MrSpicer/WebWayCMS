using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Identity;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Accounts.Microsoft.MicrosoftSignInModule))]

namespace WebWayCMS.Accounts.Microsoft;

/// <summary>Microsoft sign-in, once <c>MicrosoftAuthOptions</c>' client id and secret are configured.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class MicrosoftSignInModule : IWebWayCmsModule
{
    public bool NeedsCatalog => true;

    public IReadOnlyCollection<Type> DependsOn => [typeof(WebWayCMS.Accounts.AccountsModule)];

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        var options = new MicrosoftAuthOptions();
        cms.Configuration.GetSection(MicrosoftAuthOptions.SectionName).Bind(options);
        if (string.IsNullOrEmpty(options.ClientId) || string.IsNullOrEmpty(options.ClientSecret))
            return;

        services.AddAuthentication().AddMicrosoftAccount(o =>
        {
            o.ClientId = options.ClientId;
            o.ClientSecret = options.ClientSecret;
        });
        // The sign-in form posts to the site, which redirects the browser to the provider; browsers check that
        // redirect against the CSP's form-action.
        services.PostConfigure<CspOptions>(csp => csp.FormActionSources.Add("https://login.microsoftonline.com"));
    }
}
