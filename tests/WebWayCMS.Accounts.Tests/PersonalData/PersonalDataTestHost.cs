using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Tests;

namespace WebWayCMS.Accounts.Tests.PersonalData;

internal static class PersonalDataTestHost
{
    public static ServiceProvider Create(bool withCatalog = true, bool withContent = true)
    {
        var db = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton<ICmsModelExtension, PasskeyModelMarker>();
        services.AddSingleton<ICmsModelExtension>(new ModuleModelExtension(typeof(AccountsDbContext)));
        services.AddDbContext<AccountsDbContext>(o => o
            .UseInMemoryDatabase(db)
            .ReplaceService<IModelCacheKeyFactory, CmsModelCacheKeyFactory>()
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddIdentityCore<IdentityUser>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AccountsDbContext>()
            .AddDefaultTokenProviders();
        if (withCatalog)
            services.AddDbContext<CatalogDbContext>(o => o.UseInMemoryDatabase(db + "-catalog"));
        if (withContent)
            services.AddDbContext<CmsDbContext>(o => o
                .UseInMemoryDatabase(db + "-content")
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        return services.BuildServiceProvider();
    }

    public static async Task CreateRolesAsync(RoleManager<IdentityRole> roles)
    {
        foreach (var role in UserProfileRules.BuiltInRoles)
            await roles.CreateAsync(new IdentityRole(role));
    }

    public static async Task<IdentityUser> CreateUserAsync(
        UserManager<IdentityUser> users, string email, string? password = null, params string[] roles)
    {
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        var result = password == null ? await users.CreateAsync(user) : await users.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        if (roles.Length > 0)
            await users.AddToRolesAsync(user, roles);
        return user;
    }
}
