using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Accounts.Tokens;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Services.Permissions;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.ContentApi.ContentApiModule))]

namespace WebWayCMS.ContentApi;

/// <summary>The management API at <c>/api/content</c>, on admin hosts.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class ContentApiModule : IWebWayCmsModule
{
    public CmsHostKinds HostKinds => CmsHostKinds.Admin;

    public bool NeedsCatalog => true;

    public IReadOnlyCollection<Type> DependsOn => [typeof(WebWayCMS.Accounts.AccountsModule), typeof(WebWayCMS.Admin.AdminModule)];

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(ContentApiModule).Assembly);
        cms.AddPermission(ContentApiPermissions.Use, "Use the content API", "ContentApi");
        services.AddSingleton(new ApiTokenUse(ContentApiPermissions.Use, "Content API"));
        services.Configure<ContentApiOptions>(cms.Configuration.GetSection(ContentApiOptions.SectionName));
        services.AddSiteSettingKey(ContentApiOptions.EnabledKey);

        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ContentApiAuthenticationHandler>(ContentApiAuthenticationHandler.SchemeName, null);
        services.Configure<AuthorizationOptions>(o => o.AddPolicy(ContentApiController.PolicyName, p => p
            .AddAuthenticationSchemes(ContentApiAuthenticationHandler.SchemeName)
            .RequireAuthenticatedUser()
            .AddRequirements(
                new PermissionRequirement(ContentApiPermissions.Use), new ApiTokenSiteRequirement { AllowWithoutToken = true })));
        services.AddScoped<ContentApiRequestFilter>();
        services.AddScoped<ContentApiExceptionFilter>();
        services.AddContentApiDocument();
    }
}
