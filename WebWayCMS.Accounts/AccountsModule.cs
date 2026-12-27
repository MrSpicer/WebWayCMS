using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using WebWayCMS.Accounts.Localization;
using WebWayCMS.Accounts.Navigation;
using WebWayCMS.Accounts.Tokens;
using WebWayCMS.Caching;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Forms.Localization;
using WebWayCMS.Startup;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Accounts.AccountsModule))]

namespace WebWayCMS.Accounts;

/// <summary>User accounts on ASP.NET Core Identity: the sign-in and account pages, passkeys, two-factor sign-in, account email, rate limits on the sign-in endpoints, the built-in roles, the first admin and personal API tokens.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class AccountsModule : IWebWayCmsModule
{
    public bool NeedsCatalog => true;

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
        services.AddHostedService<WebWayCMS.Accounts.PersonalData.PendingErasureService>();
        cms.AddMigrationsContext<AccountsDbContext>(AccountsDbContext.HistoryTable);
        AddApiTokens(cms);
        CmsIdentityRegistration.ConfigureAuthorization(services, cms.Configuration);
        CmsIdentityRegistration.ConfigureRateLimiting(services, cms.Configuration);
        cms.AddPipelineStep(CmsPipelinePosition.AfterRouting, web => web.UseRateLimiter());
        // The pages are per user.
        services.Configure<UncachedPathOptions>(o => o.Paths.Add("/Identity"));
        services.AddSingleton(new CmsScriptTexts(AccountsScriptTexts.Keys));
        if (cms.HostKind == CmsHostKinds.Admin)
            cms.AddBootStep(CmsBootPosition.BeforeRegistrations, "Roles and first admin", CmsIdentitySeeder.SeedAsync, CmsBootStepScope.NoSite);
    }

    /// <summary>
    /// Personal access tokens (Identity → Manage → API tokens). What accepts them is other modules' matter: each registers an
    /// <see cref="ApiTokenUse"/>, and without one nobody sees the page.
    /// </summary>
    private static void AddApiTokens(IWebWayCmsBuilder cms)
    {
        var services = cms.Services;
        cms.AddMigrationsContext<ApiTokensMigrationsDbContext>(ApiTokensMigrationsDbContext.HistoryTable);
        // Deleting a user revokes theirs, also from a rendering-only host.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IUserCredentialSource, ApiTokenCredentialSource>());
        cms.AddPersonalDataContributor<WebWayCMS.Accounts.PersonalData.ApiTokensPersonalDataContributor>();
        services.Configure<AuthorizationOptions>(o => o.AddPolicy(
            ApiTokenUseRequirement.PolicyName, p => p.RequireAuthenticatedUser().AddRequirements(new ApiTokenUseRequirement())));
        services.AddScoped<IAuthorizationHandler, ApiTokenUseAuthorizationHandler>();
        if (cms.HostKind != CmsHostKinds.Admin)
            return;

        services.AddScoped<IApiTokenService, ApiTokenService>();
        services.AddMemoryCache();
        services.AddSingleton<ApiTokenFailureThrottle>();
        services.AddSingleton<IAuthorizationHandler, ApiTokenSiteAuthorizationHandler>();
        // The scheme is named, never a default, so only a policy that names it accepts a token.
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(ApiTokenAuthenticationHandler.SchemeName, null);
        services.AddSingleton(sp => new AccountNavLink("ApiTokens", "API tokens")
        {
            AnyPermission = sp.GetServices<ApiTokenUse>().Select(u => u.Permission).ToList(),
        });
    }
}
