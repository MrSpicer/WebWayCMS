using Microsoft.EntityFrameworkCore;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.PersonalData;

namespace WebWayCMS.Logging.PersonalData;

/// <summary>Deletes the log rows of one database that carry a user's email, in batches.</summary>
internal static class LogEntryScrub
{
    internal const int BatchSize = 500;

    public static async Task RunAsync(LoggingDbContext context, IUserEmailLookup? emails, string userId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId) || emails == null)
            return;
        var email = await emails.FindEmailAsync(userId, ct);
        if (string.IsNullOrWhiteSpace(email))
            return;

        var needle = email.Trim().ToLowerInvariant();
        while (true)
        {
            var batch = await context.Set<LogEntryDTO>()
                .Where(r => r.Message.ToLower().Contains(needle)
                    || (r.MessageTemplate != null && r.MessageTemplate.ToLower().Contains(needle))
                    || (r.Exception != null && r.Exception.ToLower().Contains(needle))
                    || (r.RequestPath != null && r.RequestPath.ToLower().Contains(needle))
                    || (r.PropertiesJson != null && r.PropertiesJson.ToLower().Contains(needle)))
                .OrderBy(r => r.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0)
                return;
            context.RemoveRange(batch);
            await context.SaveChangesAsync(ct);
            context.ChangeTracker.Clear();
        }
    }
}
