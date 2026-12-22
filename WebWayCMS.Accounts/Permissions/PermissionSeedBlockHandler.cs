using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.EntityFrameworkCore;

using Serilog;

using WebWayCMS.Content;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Tenancy;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Services.ContentSeeding;

namespace WebWayCMS.Accounts.Permissions;

/// <summary>
/// Applies the <c>permissions</c> blocks of the content seed documents: each rule like a seed item, when its JSON changes, so a
/// rule an admin changed or removed stays so until the file changes. A site rule (and an item rule) is one per site, its hash
/// kept in the site's seed ledger; a tenant or global rule is one for many sites, so its hash is kept once, in the catalog's
/// <c>PermissionDefaultsApplied</c> ledger (key <c>seed:{rule id}:{hash}</c>), and a site seeded later does not apply it again.
/// A rule names its role (a custom role that does not exist is created), and may be on a seeded item (<c>@seed:{id}</c>,
/// resolved through the site's ledger; unresolved, it waits for the next boot). Rules are written as the system: no delegation
/// checks.
/// </summary>
public sealed class PermissionSeedBlockHandler : IContentSeedBlockHandler
{
    /// <summary>The ledger's content type key for a seeded rule.</summary>
    public const string LedgerKey = "permissions";

    private const string SeedPrefix = "@seed:";
    private static readonly ILogger Logger = Log.ForContext<PermissionSeedBlockHandler>();

    private readonly IPermissionRuleService _rules;
    private readonly CatalogDbContext _catalog;
    private readonly IContentSeedRecordService _records;
    private readonly IUserAdminService _users;
    private readonly ISiteContext? _sites;
    private readonly ITenantContext? _tenants;

    public PermissionSeedBlockHandler(
        IPermissionRuleService rules,
        CatalogDbContext catalog,
        IContentSeedRecordService records,
        IUserAdminService users,
        ISiteContext? sites = null,
        ITenantContext? tenants = null)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _records = records ?? throw new ArgumentNullException(nameof(records));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _sites = sites;
        _tenants = tenants;
    }

    public string Block => LedgerKey;

    public async Task ApplyAsync(IReadOnlyList<ContentSeedBlock> blocks, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        foreach (var block in blocks)
        {
            if (block.Value.ValueKind != JsonValueKind.Array)
            {
                Logger.Warning("The 'permissions' block of content seed source '{Source}' is not an array; ignored.", block.Source.Name);
                continue;
            }
            foreach (var element in block.Value.EnumerateArray())
                await ApplyRuleAsync(block.Source, element, ct);
        }
    }

    private async Task ApplyRuleAsync(ContentSeedSource source, JsonElement element, CancellationToken ct)
    {
        ContentSeedPermissionRule? seed;
        try
        {
            seed = element.Deserialize<ContentSeedPermissionRule>(ContentFieldMerger.JsonOptions);
        }
        catch (JsonException ex)
        {
            Logger.Warning(ex, "A permission rule in content seed source '{Source}' is malformed; skipped.", source.Name);
            return;
        }
        if (seed == null || seed.Id == Guid.Empty)
        {
            Logger.Warning("A permission rule in content seed source '{Source}' has no id; skipped.", source.Name);
            return;
        }

        var hash = Hash(element);
        var scope = !string.IsNullOrWhiteSpace(seed.Item) ? PermissionRuleScope.Site : seed.Scope?.Trim().ToLowerInvariant() switch
        {
            null or "" or "site" => PermissionRuleScope.Site,
            "tenant" => PermissionRuleScope.Tenant,
            "global" or "system" => PermissionRuleScope.System,
            _ => (PermissionRuleScope)(-1),
        };
        Guid? scopeId = scope switch
        {
            PermissionRuleScope.Site => SiteId(),
            PermissionRuleScope.Tenant => _tenants?.TenantId,
            _ => null,
        };
        // One rule per site (or tenant) the seed applies to; a global rule is one rule.
        var id = scopeId is { } scoped ? Derive(seed.Id, scoped) : seed.Id;
        var key = $"seed:{id}:{hash}";
        if (scope == PermissionRuleScope.Site
                ? (await _records.GetAsync(seed.Id, ct))?.ContentHash == hash
                : await _catalog.Set<PermissionDefaultAppliedDTO>().AsNoTracking().AnyAsync(a => a.Key == key, ct))
            return;

        var rule = await RuleAsync(seed, source, id, scope, scopeId, ct);
        if (rule == null)
            return;
        if (PermissionRuleService.Validate(rule) is { } invalid)
        {
            Logger.Error("Permission rule {SeedId} in content seed source '{Source}' is not valid: {Error}", seed.Id, source.Name, invalid);
            return;
        }
        if (await RoleAsync(rule.RoleName, ct) is not { } role)
        {
            Logger.Warning("Permission rule {SeedId} in content seed source '{Source}' names role '{Role}', which can't be created; skipped.",
                seed.Id, source.Name, rule.RoleName);
            return;
        }
        rule = rule with { RoleName = role };

        // The rule replaces the one the seed wrote before (same id), wherever it is.
        await _rules.RemoveAsync(rule.Id, ct);
        var (added, error) = await _rules.AddAsync(rule, ct);
        if (!added)
        {
            Logger.Error("Permission rule {SeedId} in content seed source '{Source}' was not saved: {Error}", seed.Id, source.Name, error);
            return;
        }
        if (scope == PermissionRuleScope.Site)
        {
            await _records.UpsertAsync(new ContentSeedRecordDTO
            {
                SeedId = seed.Id,
                ContentTypeKey = LedgerKey,
                NodeId = rule.NodeId ?? Guid.Empty,
                ContentHash = hash,
                Source = source.Name,
                AppliedUtc = DateTime.UtcNow,
            }, ct);
        }
        else
        {
            _catalog.Set<PermissionDefaultAppliedDTO>().Add(new PermissionDefaultAppliedDTO { Key = key, AppliedUtc = DateTime.UtcNow });
            await _catalog.SaveChangesAsync(ct);
        }
        Logger.Information("Seeded permission rule {SeedId}: {Effect} {Permission} for {Role}.", seed.Id, rule.Effect, rule.Permission, rule.RoleName);
    }

    /// <summary>The rule <paramref name="seed"/> stands for on this site, or null (logged) when it can't be applied yet.</summary>
    private async Task<PermissionRuleDTO?> RuleAsync(
        ContentSeedPermissionRule seed, ContentSeedSource source, Guid id, PermissionRuleScope scope, Guid? scopeId, CancellationToken ct)
    {
        Guid? node = null;
        if (!string.IsNullOrWhiteSpace(seed.Item))
        {
            node = await ItemAsync(seed.Item.Trim(), ct);
            if (node == null)
            {
                Logger.Warning("Permission rule {SeedId} in content seed source '{Source}' is on item '{Item}', which is not seeded yet; retried next boot.",
                    seed.Id, source.Name, seed.Item);
                return null;
            }
        }

        return new PermissionRuleDTO
        {
            Id = id,
            RoleName = seed.Role?.Trim() ?? string.Empty,
            Permission = seed.Permission?.Trim() ?? string.Empty,
            Effect = seed.Effect,
            Scope = scope,
            ScopeId = scopeId,
            TargetKind = node != null ? PermissionTargetKind.Item : seed.Target,
            TargetKey = node != null || string.IsNullOrWhiteSpace(seed.TargetKey) ? null : seed.TargetKey.Trim(),
            NodeId = node,
            Coverage = node != null ? seed.Coverage : PermissionItemCoverage.ItemAndDescendants,
            OwnContentOnly = seed.OwnContentOnly,
            Culture = seed.Culture?.Trim(),
            Segment = string.IsNullOrWhiteSpace(seed.Segment) ? null : seed.Segment.Trim(),
            VersionState = seed.VersionState,
        };
    }

    /// <summary>The node <paramref name="item"/> names: a node id, or a seeded item's node (null until it is seeded).</summary>
    private async Task<Guid?> ItemAsync(string item, CancellationToken ct)
    {
        if (!item.StartsWith(SeedPrefix, StringComparison.OrdinalIgnoreCase))
            return Guid.TryParse(item, out var id) && id != Guid.Empty ? id : null;
        if (!Guid.TryParse(item[SeedPrefix.Length..], out var seedId))
            return null;
        var record = await _records.GetAnyAsync(seedId, ct);
        return record?.NodeId is { } node && node != Guid.Empty && record.ContentTypeKey != LedgerKey ? node : null;
    }

    /// <summary>The role as it is stored, creating a custom role that does not exist; a reserved name as the CMS spells it.</summary>
    private async Task<string?> RoleAsync(string name, CancellationToken ct)
    {
        if (string.Equals(name, PermissionHolders.Everyone, StringComparison.OrdinalIgnoreCase))
            return PermissionHolders.Everyone;
        if (string.Equals(name, PermissionHolders.SignedIn, StringComparison.OrdinalIgnoreCase))
            return PermissionHolders.SignedIn;
        var existing = (await _users.ListRolesAsync(ct)).Select(r => r.Name)
            .FirstOrDefault(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
            return existing;
        return (await _users.CreateRoleAsync(name, "content seed", ct)).Success ? name : null;
    }

    private Guid? SiteId()
    {
        try
        {
            return _sites?.SiteId;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The same id for the same seed rule on the same site or tenant, and another for each other one.</summary>
    private static Guid Derive(Guid seedId, Guid scopeId)
        => new(SHA256.HashData([.. seedId.ToByteArray(), .. scopeId.ToByteArray()]).AsSpan(0, 16));

    /// <summary>The rule's JSON, without its whitespace, hashed: a change to the file re-applies it.</summary>
    private static string Hash(JsonElement element)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonNode.Parse(element.GetRawText())!.ToJsonString())));
}
