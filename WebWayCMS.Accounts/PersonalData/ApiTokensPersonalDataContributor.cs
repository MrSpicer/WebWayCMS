using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Accounts.PersonalData;

/// <summary>The user's API tokens: their names and created, expiry and last-used dates (never the hash).</summary>
public sealed class ApiTokensPersonalDataContributor : IPersonalDataContributor
{
    private readonly AccountsDbContext _context;

    public ApiTokensPersonalDataContributor(AccountsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    // The section's name in every export so far: a reader of one looks for it.
    public string SectionName => "Mcp";

    public PersonalDataStore Store => PersonalDataStore.Catalog;

    public async Task<object?> ExportAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return null;
        return await _context.Set<ApiTokenDTO>().AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderBy(t => t.CreatedUtc).ThenBy(t => t.Id)
            .Select(t => new { t.Name, t.CreatedUtc, t.ExpiresUtc, t.LastUsedUtc })
            .ToListAsync(ct);
    }

    public async Task EraseAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return;
        var ids = await _context.Set<ApiTokenDTO>().Where(t => t.UserId == userId).Select(t => t.Id).ToListAsync(ct);
        if (ids.Count == 0)
            return;
        _context.Set<ApiTokenSiteDTO>().RemoveRange(
            await _context.Set<ApiTokenSiteDTO>().Where(s => ids.Contains(s.TokenId)).ToListAsync(ct));
        _context.Set<ApiTokenDTO>().RemoveRange(
            await _context.Set<ApiTokenDTO>().Where(t => ids.Contains(t.Id)).ToListAsync(ct));
        await _context.SaveChangesAsync(ct);
    }
}
