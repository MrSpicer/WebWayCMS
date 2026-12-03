using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsIdentitySeeder
{
    internal static WebApplication EnsureCmsRolesAndAdminSeeded(this WebApplication app, bool throwOnError = false)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_ROLESEED"))
        {
            Log.ForContext(typeof(CmsIdentitySeeder)).Information("Skipping role/admin seeding due to WEBWAYCMS_SKIP_ROLESEED=true");
            return app;
        }

        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var logger = Log.ForContext(typeof(CmsIdentitySeeder));

        try
        {
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
            var config = services.GetRequiredService<IConfiguration>();

            var roles = UserProfileRules.BuiltInRoles;
            foreach (var role in roles)
            {
                var exists = roleManager.RoleExistsAsync(role).GetAwaiter().GetResult();
                if (!exists)
                {
                    var r = roleManager.CreateAsync(new IdentityRole(role)).GetAwaiter().GetResult();
                    if (!r.Succeeded)
                    {
                        logger.Warning("Failed to create role {Role}: {Errors}", role, string.Join(", ", r.Errors.Select(e => e.Description)));
                    }
                }
            }

            var adminEmail = config["AdminUser:Email"];
            var adminPassword = config["AdminUser:Password"];
            if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
            {
                logger.Warning("Admin user not created - missing AdminUser:Email or AdminUser:Password configuration.");
                return app;
            }

            // The configured admin is created once. Only the account this boot created gets the Admin role: an
            // existing one is left as the admins have made it, so removing its Admin role (or deleting it) is not
            // undone at the next restart — otherwise the config entry would be a standing way back into Admin.
            var admin = userManager.FindByEmailAsync(adminEmail).GetAwaiter().GetResult();
            if (admin != null)
            {
                logger.Warning(
                    "AdminUser:Password is still configured but the admin user {Email} already exists. It is used only to create the first admin; remove it from configuration.",
                    adminEmail);
                return app;
            }

            admin = new IdentityUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
            var cr = userManager.CreateAsync(admin, adminPassword).GetAwaiter().GetResult();
            if (!cr.Succeeded)
            {
                // Nothing was saved, so stop here: the role grant below would fail on the unsaved user with a
                // foreign-key error that hides the real cause (usually a password that fails the policy).
                throw new InvalidOperationException(
                    $"Could not create the admin user {adminEmail} from AdminUser:Email/AdminUser:Password: {Describe(cr)} " +
                    "Fix AdminUser:Password (it must meet the password policy) and restart.");
            }

            var ar = userManager.AddToRoleAsync(admin, UserProfileRules.AdminRole).GetAwaiter().GetResult();
            if (!ar.Succeeded)
            {
                // An existing account is never re-granted Admin, so an admin left without the role would stay
                // that way. Remove it so the next boot creates it again.
                var dr = userManager.DeleteAsync(admin).GetAwaiter().GetResult();
                var cleanup = dr.Succeeded
                    ? "The account was removed so the next boot retries."
                    : $"Removing the account also failed: {Describe(dr)} Delete it before restarting.";
                throw new InvalidOperationException(
                    $"Could not add the admin user {adminEmail} to the {UserProfileRules.AdminRole} role: {Describe(ar)} {cleanup}");
            }
        }
        catch (Exception ex)
        {
            Log.ForContext(typeof(CmsIdentitySeeder)).Error(ex, "An error occurred seeding roles/admin user.");
            if (throwOnError)
            {
                throw;
            }
        }

        return app;
    }

    // Identity's descriptions are sentences ("Passwords must be at least 12 characters."), so join them with spaces.
    private static string Describe(IdentityResult result) => string.Join(" ", result.Errors.Select(e => e.Description));
}
