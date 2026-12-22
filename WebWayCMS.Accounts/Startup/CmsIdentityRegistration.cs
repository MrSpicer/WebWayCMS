using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Identity;
using WebWayCMS.Users;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsIdentityRegistration
{
    internal static void ConfigureAuthorization(IServiceCollection services, IConfiguration configuration)
    {
        services.AddDefaultIdentity<IdentityUser>(
                identityOptions =>
                {
                    identityOptions.SignIn.RequireConfirmedEmail = true;
                    identityOptions.SignIn.RequireConfirmedAccount = true;
                    identityOptions.Password.RequireDigit = true;
                    identityOptions.Password.RequireLowercase = true;
                    identityOptions.Password.RequireNonAlphanumeric = true;
                    identityOptions.Password.RequireUppercase = true;
                    identityOptions.Password.RequiredLength = 12;

                    identityOptions.User.RequireUniqueEmail = true;

                    // Schema version 3 is what adds the AspNetUserPasskeys table (passkey/WebAuthn support).
                    identityOptions.Stores.SchemaVersion = IdentitySchemaVersions.Version3;

                    identityOptions.Lockout.AllowedForNewUsers = true;
                    identityOptions.Lockout.MaxFailedAccessAttempts = 5;
                    identityOptions.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                }
                )
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AccountsDbContext>()
            // Records each user's last sign-in on their profile.
            .AddSignInManager<CmsSignInManager>()
            // Invitation links: their own provider, so they outlive a 1-day password-reset link.
            .AddTokenProvider<InvitationTokenProvider>(InvitationTokenProvider.ProviderName);

        services.AddCmsPipelineStep(CmsPipelinePosition.Authentication, app => app.UseAuthentication());
        services.AddCmsPipelineStep(CmsPipelinePosition.Endpoints, app => app.MapPasskeyEndpoints());

        ConfigureUserManagement(services, configuration);
        // Sign-in providers are modules of their own; the pages list whatever schemes are registered.
        services.AddAuthentication();
        ConfigureEmailSender(services, configuration);

        services.Configure<IdentityPasskeyOptions>(configuration.GetSection("Passkeys"));

        services.ConfigureApplicationCookie(cookieOptions =>
        {
            cookieOptions.Cookie.HttpOnly = true;
            cookieOptions.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            cookieOptions.Cookie.SameSite = SameSiteMode.Lax;
        });

        services.AddOptions<AuthCookieOptions>()
            .Bind(configuration.GetSection(AuthCookieOptions.SectionName))
            .Validate(o => o.IsValid(),
                $"'{AuthCookieOptions.SectionName}:LifetimeHours' must be between {AuthCookieOptions.MinLifetimeHours} and {AuthCookieOptions.MaxLifetimeHours}.")
            .ValidateOnStart();
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<IOptions<AuthCookieOptions>>((cookieOptions, authCookie) =>
            {
                cookieOptions.ExpireTimeSpan = TimeSpan.FromHours(authCookie.Value.LifetimeHours);
                cookieOptions.SlidingExpiration = authCookie.Value.SlidingExpiration;
            });
    }

    /// <summary>
    /// The user-admin service (the sign-in manager records last logins through it in both modes), the invitation
    /// lifetime and the public registration switch. The admin-only pieces (the management model, account emails)
    /// are registered by the User Management module.
    /// </summary>
    private static void ConfigureUserManagement(IServiceCollection services, IConfiguration configuration)
    {
        // Replaces cookie/token role claims with the effective grants for the request's site.
        services.AddScoped<IClaimsTransformation, SiteRoleClaimsTransformation>();
        // What scheduled work done in a user's name runs as.
        services.AddScoped<IUserPrincipalSource, IdentityUserPrincipalSource>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<ISiteGrantService, SiteGrantService>();
        services.AddScoped<WebWayCMS.Accounts.Permissions.IPermissionRuleAdmin, WebWayCMS.Accounts.Permissions.PermissionRuleAdmin>();
        // The content seed's "permissions" blocks (rules, and the custom roles they name).
        services.AddScoped<WebWayCMS.Services.ContentSeeding.IContentSeedBlockHandler, WebWayCMS.Accounts.Permissions.PermissionSeedBlockHandler>();
        // The invitation-acceptance logic behind the AcceptInvitation page (both modes; a rendering-only
        // host still serves the page, it just has no one inviting).
        services.AddScoped<Users.IAcceptInvitationService, Users.AcceptInvitationService>();

        services.AddOptions<UserManagementOptions>()
            .Bind(configuration.GetSection(UserManagementOptions.SectionName))
            .Validate(o => o.IsValid(), UserManagementOptions.ValidationMessage)
            .ValidateOnStart();
        services.AddOptions<InvitationTokenProviderOptions>()
            .Configure<Microsoft.Extensions.Options.IOptions<UserManagementOptions>>((tokens, userManagement) =>
                tokens.TokenLifespan = TimeSpan.FromDays(userManagement.Value.InvitationLifetimeDays));

        services.Configure<IdentityRegistrationOptions>(configuration.GetSection(IdentityRegistrationOptions.SectionName));
        services.AddSiteOptions<IdentityRegistrationOptions>(IdentityRegistrationOptions.SectionName);
        services.AddSiteOptions<SmtpOptions>(SmtpOptions.SectionName);
    }

    private static void ConfigureEmailSender(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));

        // SmtpEmailSender is registered unconditionally: an unconfigured SMTP host is only an error
        // when a send is actually attempted, and the sender throws naming the missing key then.
        // AddDefaultIdentity seeds a NoOpEmailSender IEmailSender before this runs, so TryAdd* alone
        // would be a no-op. Replace that framework default with the real sender, but leave a
        // host-registered IEmailSender untouched (a host that registers its own sender keeps it).
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(IEmailSender));
        if (existing is null || existing.ImplementationType == typeof(NoOpEmailSender))
        {
            services.Replace(ServiceDescriptor.Scoped(typeof(IEmailSender), sp => new SmtpEmailSender(
                sp.GetRequiredService<IOptions<SmtpOptions>>(), null, sp.GetService<ISiteSettings>())));
        }
    }

    internal static void ConfigureRateLimiting(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthRateLimitOptions>()
            .Bind(configuration.GetSection(AuthRateLimitOptions.SectionName))
            .Validate(o => o.IsValid(),
                $"'{AuthRateLimitOptions.SectionName}:PermitLimit' and '{AuthRateLimitOptions.SectionName}:WindowSeconds' must be at least 1.")
            .ValidateOnStart();

        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<AuthRateLimitOptions>>((options, authLimits) =>
            {
                var limits = authLimits.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.GlobalLimiter = System.Threading.RateLimiting.PartitionedRateLimiter.Create<HttpContext, string>(
                    context => AuthRateLimiting.GetPartition(context, limits));
            });
    }
}
