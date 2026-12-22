using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Interfaces;
using WebWayCMS.Mcp;
using WebWayCMS.Users;
using WebWayCMS.ViewComponents;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.UserManagement.UserManagementModule))]

namespace WebWayCMS.UserManagement;

/// <summary>User management: the Users and User Roles widgets, their pages and the MCP user tools.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class UserManagementModule : IWebWayCmsModule
{
    public CmsHostKinds HostKinds => CmsHostKinds.Admin;

    public IReadOnlyCollection<Type> DependsOn => [typeof(WebWayCMS.Admin.AdminModule)];

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(UserManagementModule).Assembly);
        services.AddScoped<IUserAccountLinks, UserAccountLinks>();
        services.AddScoped<IUserAccountEmails, UserAccountEmails>();
        services.AddScoped<IUserManagementModel, UserManagementModel>();
        // The Users widget owns its edit/{userId:guid} management route (registered when its page publishes).
        services.AddScoped<UsersViewComponent>();
        services.AddScoped<IRoutableViewComponent>(sp => sp.GetRequiredService<UsersViewComponent>());
        services.AddMcpToolset<UserToolset>();
        services.AddMcpToolset<PermissionToolset>();
    }
}
