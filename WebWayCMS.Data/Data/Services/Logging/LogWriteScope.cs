namespace WebWayCMS.Data.Services.Logging;

/// <summary>
/// The database-logging recursion guard. The writer runs every store write inside <see cref="Enter"/>; anything
/// logged on that async flow meanwhile (EF Core's own command or error logs, say) reports
/// <see cref="IsActive"/> and is never queued, so writing a log entry can never produce another one to write.
/// </summary>
public static class LogWriteScope
{
    private static readonly AsyncLocal<bool> Active = new();

    /// <summary>True on an async flow that is writing log entries to the store.</summary>
    public static bool IsActive => Active.Value;

    /// <summary>Marks the current async flow as writing until the returned scope is disposed.</summary>
    public static IDisposable Enter()
    {
        var previous = Active.Value;
        Active.Value = true;
        return new Scope(previous);
    }

    private sealed class Scope(bool previous) : IDisposable
    {
        public void Dispose() => Active.Value = previous;
    }
}
