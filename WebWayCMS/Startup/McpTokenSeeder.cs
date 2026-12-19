using System.Diagnostics.CodeAnalysis;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Data.Services;
using WebWayCMS.Mcp;

namespace WebWayCMS.Startup;

/// <summary>
/// Creates the <c>Mcp:SeedTokens</c> personal access tokens, so a development host (the TestHost, the
/// Playwright suite, curl checks) has a known MCP token. Development only, unless
/// <c>Mcp:AllowSeedTokensOutsideDevelopment</c> opts a throwaway Production-mode stack in: a seeded
/// plaintext lives in configuration, which is fine for a localhost throwaway and never for a real deployment.
/// </summary>
[ExcludeFromCodeCoverage]
internal static class McpTokenSeeder
{
    internal static async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var logger = Log.ForContext(typeof(McpTokenSeeder));
        var options = services.GetRequiredService<IOptions<McpOptions>>().Value;
        if (!options.Enabled || options.SeedTokens.Count == 0)
            return;

        var environment = services.GetRequiredService<IHostEnvironment>();
        if (!environment.IsDevelopment())
        {
            if (!options.AllowSeedTokensOutsideDevelopment)
            {
                logger.Warning("Ignoring {Count} Mcp:SeedTokens entries: seed tokens apply only in the Development environment.",
                    options.SeedTokens.Count);
                return;
            }

            logger.Warning("Applying {Count} Mcp:SeedTokens entries in the {Environment} environment because Mcp:AllowSeedTokensOutsideDevelopment is set. Never set it on a real deployment.",
                options.SeedTokens.Count, environment.EnvironmentName);
        }

        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var tokens = services.GetRequiredService<IApiTokenService>();

        foreach (var seed in options.SeedTokens)
        {
            var user = await userManager.FindByEmailAsync(seed.UserEmail);
            if (user == null)
            {
                logger.Warning("MCP seed token {Name} skipped: no user has its configured UserEmail.", seed.Name);
                continue;
            }

            var (success, error) = await tokens.UpsertSeedTokenAsync(user.Id, seed.Name, seed.Token, ct);
            if (success)
                logger.Information("MCP seed token {Name} is live.", seed.Name);
            else
                logger.Warning("MCP seed token {Name} not created: {Error}", seed.Name, error);
        }
    }
}
