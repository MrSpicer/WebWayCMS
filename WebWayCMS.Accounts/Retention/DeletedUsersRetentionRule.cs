using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Retention;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Accounts.Retention;

/// <summary>
/// Soft-deleted users are erased <c>DataRetention:DeletedUsers</c> days (30 by default) after <c>DeletedUtc</c>, through
/// the personal data service, using the last-Admin guard as a manual purge.
/// </summary>
public sealed class DeletedUsersRetentionRule : IDataRetentionRule
{
    public const int DefaultRetentionDays = 30;

    public string Key => "DeletedUsers";

    public int DefaultDays => DefaultRetentionDays;

    public bool PerSite => false;

    public async Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var context = services.GetRequiredService<AccountsDbContext>();
        var personal = services.GetRequiredService<IPersonalDataService>();
        var users = services.GetRequiredService<IUserAdminService>();
        var ids = await context.Set<UserProfileDTO>().AsNoTracking()
            .Where(p => p.IsDeleted && p.DeletedUtc != null && p.DeletedUtc < cutoffUtc)
            .OrderBy(p => p.DeletedUtc).ThenBy(p => p.UserId)
            .Select(p => p.UserId).ToListAsync(ct);
        var removed = 0;
        foreach (var id in ids)
        {
            if (!(await users.CanSelfDeleteAsync(id, ct)).Success)
                continue;
            if ((await personal.EraseAsync(id, ct)).Success)
                removed++;
        }
        return removed;
    }
}
