using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using WebWayCMS.Accounts.Navigation;
using WebWayCMS.Admin;
using WebWayCMS.Admin.Navigation;
using WebWayCMS.Caching;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Forms.Localization;
using WebWayCMS.Mcp.Localization;
using WebWayCMS.Startup;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Mcp.McpModule))]

namespace WebWayCMS.Mcp;

/// <summary>The MCP server, and the personal API tokens it accepts.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class McpModule : IWebWayCmsModule
{
    public bool NeedsCatalog => true;

    public IReadOnlyCollection<Type> DependsOn => [typeof(WebWayCMS.Accounts.AccountsModule)];

    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(McpModule).Assembly);
        McpPermissions.Declare(cms);
        cms.AddMigrationsContext<ApiTokensMigrationsDbContext>(ApiTokensMigrationsDbContext.HistoryTable);

        // Personal access tokens (Identity → Manage → API tokens, /wadmin/apitokens, the /mcp scheme). Deleting a user
        // revokes theirs, also from a rendering-only host.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IUserCredentialSource, ApiTokenCredentialSource>());
        cms.AddPersonalDataContributor<PersonalData.McpPersonalDataContributor>();
        if (cms.HostKind != CmsHostKinds.Admin)
            return;

        services.AddScoped<IApiTokenService, ApiTokenService>();
        // Only Admins may use MCP.
        services.AddSingleton(new AccountNavLink("ApiTokens", "API tokens", McpPermissions.Use));
        services.AddSingleton(new AdminNavLink("/wadmin/apitokens", "API Tokens"));
        services.AddSingleton(new CmsScriptTexts(McpScriptTexts.Keys));

        services.AddWebWayCmsMcp(cms.Configuration);
        var path = cms.Configuration.GetSection(McpOptions.SectionName).Get<McpOptions>()?.Path ?? new McpOptions().Path;
        services.Configure<UncachedPathOptions>(o => o.Paths.Add(path));
        services.Configure<AdminPathOptions>(o => o.Paths.UnionWith([path, McpTokenAuthenticationHandler.ResourceMetadataPath]));
        cms.AddBootStep(CmsBootPosition.BeforeRegistrations, "MCP seed tokens", McpTokenSeeder.SeedAsync, CmsBootStepScope.NoSite);
        cms.AddPipelineStep(CmsPipelinePosition.BeforeRouting, web => web.Use(next => async context =>
        {
            if (context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase)
                && context.RequestServices.GetService<ISiteSettings>()?.Get("Mcp:Enabled") is { } enabled
                && bool.TryParse(enabled, out var on) && !on)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            await next(context);
        }));
        cms.AddPipelineStep(CmsPipelinePosition.Endpoints, web => web.MapWebWayCmsMcp());
    }
}
