using System.Diagnostics.CodeAnalysis;

using System.Security.Claims;

using ModelContextProtocol;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Mcp;

/// <summary>Shared authorization and guard checks for catalog/topology toolsets.</summary>
[ExcludeFromCodeCoverage]
internal static class CatalogMcpHelpers
{
    public const string ForbiddenMessage = "This action requires the system Admin role.";
    public const string SiteForbiddenMessage = "This action requires an Admin grant for that site.";

    public static async Task RequireSystemAdminAsync(
        IMcpCaller? caller, ISiteGrantService? grants, CancellationToken ct = default)
    {
        if (caller?.User == null)
            throw new McpException(ForbiddenMessage);
        var allowed = grants != null
            ? await grants.IsSystemAdminAsync(caller.User, ct)
            : caller.User.HasClaim("wwc:system_admin", "true");
        if (!allowed)
            throw new McpException(ForbiddenMessage);
    }

    public static async Task RequireSiteAdminAsync(
        IMcpCaller? caller, ISiteGrantService? grants, Guid siteId, Guid? tenantId, CancellationToken ct = default)
    {
        if (caller?.User == null)
            throw new McpException(SiteForbiddenMessage);
        var allowed = grants != null
            ? await grants.IsSiteAdminAsync(caller.User, siteId, tenantId, ct)
            : McpToolHelpersAllowsAdmin(caller.User);
        if (!allowed)
            throw new McpException(SiteForbiddenMessage);
    }

    public static async Task CheckGuardsAsync(
        IEnumerable<ICatalogGuard>? guards, CatalogOperation operation, IMcpCaller? caller, CancellationToken ct = default)
    {
        if (guards == null)
            return;
        foreach (var guard in guards)
        {
            var decision = await guard.CheckAsync(operation, caller?.User, ct);
            if (!decision.Allowed)
                throw new McpException(decision.Message ?? "The catalog change was refused.");
        }
    }

    private static bool McpToolHelpersAllowsAdmin(ClaimsPrincipal user) => user.IsInRole("Admin");

    public static bool TryParseState(string? value, out TenantState state)
        => Enum.TryParse(value, ignoreCase: true, out state) && Enum.IsDefined(state);

    public static bool TryParseGrantScope(string? value, out SiteGrantScope scope)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            scope = SiteGrantScope.Site;
            return true;
        }
        return Enum.TryParse(value, ignoreCase: true, out scope) && Enum.IsDefined(scope);
    }

    public static bool TryParseSettingScope(string? value, out Data.Models.SiteSettingScope scope)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            scope = Data.Models.SiteSettingScope.Site;
            return true;
        }
        return Enum.TryParse(value, ignoreCase: true, out scope) && Enum.IsDefined(scope);
    }
}
