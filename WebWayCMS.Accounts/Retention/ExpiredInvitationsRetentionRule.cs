using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Retention;
using WebWayCMS.Users;

namespace WebWayCMS.Accounts.Retention;

/// <summary>
/// Unaccepted invitations are erased <c>DataRetention:ExpiredInvitations</c> days (30 by default) after their invitation
/// expires (after <see cref="UserManagementOptions.InvitationLifetimeDays"/>), through the personal data service.
/// </summary>
public sealed class ExpiredInvitationsRetentionRule : IDataRetentionRule
{
    public const int DefaultRetentionDays = 30;

    public string Key => "ExpiredInvitations";

    public int DefaultDays => DefaultRetentionDays;

    public bool PerSite => false;

    public async Task<int> RunAsync(IServiceProvider services, DateTime cutoffUtc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = services.GetRequiredService<IOptions<UserManagementOptions>>().Value;
        var context = services.GetRequiredService<AccountsDbContext>();
        var personal = services.GetRequiredService<IPersonalDataService>();
        var invitedBefore = cutoffUtc.AddDays(-options.InvitationLifetimeDays);
        var ids = await (
                from p in context.Set<UserProfileDTO>().AsNoTracking()
                where !p.IsDeleted && p.InvitedUtc != null && p.InvitedUtc < invitedBefore
                join u in context.Set<IdentityUser>().AsNoTracking() on p.UserId equals u.Id
                where u.PasswordHash == null && !u.EmailConfirmed
                orderby p.InvitedUtc, p.UserId
                select p.UserId)
            .ToListAsync(ct);
        var removed = 0;
        foreach (var id in ids)
        {
            if ((await personal.EraseAsync(id, ct)).Success)
                removed++;
        }
        return removed;
    }
}
