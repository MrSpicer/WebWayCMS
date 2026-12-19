using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Serilog;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Startup;

[ExcludeFromCodeCoverage]
internal static class CmsIdentitySeeder
{
    internal static async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        if (CmsStartupHelpers.IsSkipped("WEBWAYCMS_SKIP_ROLESEED"))
        {
            Log.ForContext(typeof(CmsIdentitySeeder)).Information("Skipping role/admin seeding due to WEBWAYCMS_SKIP_ROLESEED=true");
            return;
        }

        var logger = Log.ForContext(typeof(CmsIdentitySeeder));

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var config = services.GetRequiredService<IConfiguration>();

        var roles = UserProfileRules.BuiltInRoles;
        foreach (var role in roles)
        {
            var exists = await roleManager.RoleExistsAsync(role);
            if (!exists)
            {
                var r = await roleManager.CreateAsync(new IdentityRole(role));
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
            return;
        }

        // The configured admin is created once. Only the account this boot created gets the Admin role: an
        // existing one is left as the admins have made it, so removing its Admin role (or deleting it) is not
        // undone at the next restart — otherwise the config entry would be a standing way back into Admin.
        var admin = await userManager.FindByEmailAsync(adminEmail);
        if (admin != null)
        {
            logger.Warning(
                "AdminUser:Password is still configured but the admin user {Email} already exists. It is used only to create the first admin; remove it from configuration.",
                adminEmail);
            return;
        }

        admin = new IdentityUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
        var cr = await userManager.CreateAsync(admin, adminPassword);
        if (!cr.Succeeded)
        {
            // Nothing was saved, so stop here: the role grant below would fail on the unsaved user with a
            // foreign-key error that hides the real cause (usually a password that fails the policy).
            throw new InvalidOperationException(
                $"Could not create the admin user {adminEmail} from AdminUser:Email/AdminUser:Password: {Describe(cr)} " +
                "Fix AdminUser:Password (it must meet the password policy) and restart.");
        }

        var ar = await userManager.AddToRoleAsync(admin, UserProfileRules.AdminRole);
        if (!ar.Succeeded)
        {
            // An existing account is never re-granted Admin, so an admin left without the role would stay
            // that way. Remove it so the next boot creates it again.
            var dr = await userManager.DeleteAsync(admin);
            var cleanup = dr.Succeeded
                ? "The account was removed so the next boot retries."
                : $"Removing the account also failed: {Describe(dr)} Delete it before restarting.";
            throw new InvalidOperationException(
                $"Could not add the admin user {adminEmail} to the {UserProfileRules.AdminRole} role: {Describe(ar)} {cleanup}");
        }

        // Authorization reads grants; the first admin is a system Admin.
        var accounts = services.GetRequiredService<AccountsDbContext>();
        if (!accounts.Set<SiteGrantDTO>().Any(g => g.UserId == admin.Id
            && g.Scope == SiteGrantScope.System && g.RoleName == UserProfileRules.AdminRole))
        {
            accounts.Set<SiteGrantDTO>().Add(new SiteGrantDTO
            {
                Id = Guid.NewGuid(),
                UserId = admin.Id,
                RoleName = UserProfileRules.AdminRole,
                Scope = SiteGrantScope.System
            });
            await accounts.SaveChangesAsync(ct);
        }
    }

    // Identity's descriptions are sentences ("Passwords must be at least 12 characters."), so join them with spaces.
    private static string Describe(IdentityResult result) => string.Join(" ", result.Errors.Select(e => e.Description));
}
