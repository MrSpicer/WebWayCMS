using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Users;

/// <summary>The MCP personal access tokens as an <see cref="IUserCredentialSource"/>.</summary>
public sealed class ApiTokenCredentialSource : IUserCredentialSource
{
    private readonly AccountsDbContext _context;

    public ApiTokenCredentialSource(AccountsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public Task<int> CountActiveAsync(string userId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        return _context.Set<ApiTokenDTO>().CountAsync(
            t => t.UserId == userId && t.RevokedUtc == null && (t.ExpiresUtc == null || t.ExpiresUtc > now), ct);
    }

    public async Task<int> RevokeAllAsync(string userId, CancellationToken ct = default)
    {
        var live = await _context.Set<ApiTokenDTO>().Where(t => t.UserId == userId && t.RevokedUtc == null).ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var token in live)
            token.RevokedUtc = now;
        await _context.SaveChangesAsync(ct);
        return live.Count;
    }
}
