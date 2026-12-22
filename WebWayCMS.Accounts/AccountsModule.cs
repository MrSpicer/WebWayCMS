using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Accounts.Localization;
using WebWayCMS.Caching;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Forms.Localization;
using WebWayCMS.Startup;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Accounts.AccountsModule))]

namespace WebWayCMS.Accounts;

/// <summary>User accounts on ASP.NET Core Identity: the sign-in and account pages, passkeys, two-factor sign-in, account email, rate limits on the sign-in endpoints, the built-in roles and the first admin.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class AccountsModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(AccountsModule).Assembly);
        AccountsPermissions.Declare(cms);
        cms.AddMigrationsContext<AccountsDbContext>(AccountsDbContext.HistoryTable);
        CmsIdentityRegistration.ConfigureAuthorization(services, cms.Configuration);
        CmsIdentityRegistration.ConfigureRateLimiting(services, cms.Configuration);
        cms.AddPipelineStep(CmsPipelinePosition.AfterRouting, web => web.UseRateLimiter());
        // The pages are per user.
        services.Configure<UncachedPathOptions>(o => o.Paths.Add("/Identity"));
        services.AddSingleton(new CmsScriptTexts(AccountsScriptTexts.Keys));
        if (cms.HostKind == CmsHostKinds.Admin)
            cms.AddBootStep(CmsBootPosition.BeforeRegistrations, "Roles and first admin", CmsIdentitySeeder.SeedAsync, CmsBootStepScope.NoSite);
    }
}
