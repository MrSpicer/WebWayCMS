using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Permissions;

/// <summary>
/// Stores each declared default rule once, as a system rule (a boot step of the admin host): a default with a ledger row is
/// never added again, so a rule an admin changed or deleted stays as they left it.
/// </summary>
public sealed class PermissionDefaultsSeeder
{
    private readonly CatalogDbContext _catalog;
    private readonly IPermissionRuleService _rules;
    private readonly IReadOnlyList<PermissionDefaultRule> _defaults;
    private readonly TimeProvider _clock;

    public PermissionDefaultsSeeder(
        CatalogDbContext catalog, IPermissionRuleService rules, IEnumerable<PermissionDefaultRule> defaults, TimeProvider? clock = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _defaults = (defaults ?? throw new ArgumentNullException(nameof(defaults))).ToList();
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Stores the defaults not stored before; returns how many.</summary>
    public async Task<int> ApplyAsync(CancellationToken ct = default)
    {
        var applied = (await _catalog.Set<PermissionDefaultAppliedDTO>().AsNoTracking().Select(a => a.Key).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var added = 0;
        foreach (var rule in _defaults)
        {
            if (!applied.Add(rule.Key))
                continue;
            // Tracked on the catalog context, so the rule service's save stores the ledger row with the rule.
            var ledger = _catalog.Set<PermissionDefaultAppliedDTO>().Add(new PermissionDefaultAppliedDTO
            {
                Key = rule.Key,
                AppliedUtc = _clock.GetUtcNow().UtcDateTime,
            });
            var (success, error) = await _rules.AddAsync(new PermissionRuleDTO
            {
                RoleName = rule.RoleName,
                Permission = rule.Permission,
                Effect = rule.Effect,
                Scope = PermissionRuleScope.System,
                TargetKind = rule.TargetKind,
                TargetKey = rule.TargetKey,
            }, ct);
            if (!success)
            {
                ledger.State = EntityState.Detached;
                throw new InvalidOperationException($"Default permission rule '{rule.Key}' could not be stored: {error}");
            }
            added++;
        }
        return added;
    }

    /// <summary>The boot step: applies the defaults; nothing on a host built without the CMS's database services.</summary>
    public static Task RunAsync(IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.GetService<PermissionDefaultsSeeder>()?.ApplyAsync(ct) ?? Task.CompletedTask;
    }
}
