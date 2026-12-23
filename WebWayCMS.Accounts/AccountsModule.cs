using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        AccountsPermissions.DeclarePersonalData(cms);
        cms.AddCookie(new WebWayCMS.Cookies.CookieDeclaration(
            ".AspNetCore.Identity.Application", "Keeps you signed in to your account.", null, WebWayCMS.Cookies.CookieCategory.Necessary));
        cms.AddCookie(new WebWayCMS.Cookies.CookieDeclaration(
            ".AspNetCore.Identity.TwoFactorRememberMe", "Remembers this browser for two-factor sign-in.", TimeSpan.FromDays(30), WebWayCMS.Cookies.CookieCategory.Necessary));
        cms.AddCookie(new WebWayCMS.Cookies.CookieDeclaration(
            ".AspNetCore.Identity.TwoFactorUserId", "Temporarily identifies the account during two-factor sign-in.", null, WebWayCMS.Cookies.CookieCategory.Necessary));
        cms.AddCookie(new WebWayCMS.Cookies.CookieDeclaration(
            ".AspNetCore.Antiforgery.*", "Protects forms against cross-site request forgery.", null, WebWayCMS.Cookies.CookieCategory.Necessary));
        cms.AddCookie(new WebWayCMS.Cookies.CookieDeclaration(
            ".AspNetCore.Correlation.*", "Protects external sign-in against cross-site request forgery.", null, WebWayCMS.Cookies.CookieCategory.Necessary));
        cms.AddPersonalDataContributor<WebWayCMS.Accounts.PersonalData.AccountsPersonalDataContributor>();
        services.AddScoped<WebWayCMS.Accounts.PersonalData.IPersonalDataService, WebWayCMS.Accounts.PersonalData.PersonalDataService>();
        services.TryAddScoped<WebWayCMS.PersonalData.IUserEmailLookup, WebWayCMS.Accounts.PersonalData.UserEmailLookup>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<WebWayCMS.Data.Services.Retention.IDataRetentionRule, WebWayCMS.Accounts.Retention.DeletedUsersRetentionRule>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<WebWayCMS.Data.Services.Retention.IDataRetentionRule, WebWayCMS.Accounts.Retention.ExpiredInvitationsRetentionRule>());
        services.TryAddScoped<WebWayCMS.Accounts.PersonalData.IUserSitePermissionChecker, WebWayCMS.Accounts.PersonalData.UserSitePermissionChecker>();
        if (!(cms.Configuration.GetSection(WebWayCMS.TenancyOptions.SectionName).Get<WebWayCMS.TenancyOptions>()?.IsIsolated ?? false))
            services.AddHostedService<WebWayCMS.Accounts.PersonalData.PendingErasureService>();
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
