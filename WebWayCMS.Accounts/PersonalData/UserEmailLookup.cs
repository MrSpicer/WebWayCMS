using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Accounts.PersonalData;

/// <inheritdoc cref="IUserEmailLookup"/>
public sealed class UserEmailLookup : IUserEmailLookup
{
    private readonly AccountsDbContext _context;

    public UserEmailLookup(AccountsDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<string?> FindEmailAsync(string userId, CancellationToken ct = default)
        => await _context.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync(ct);
}
