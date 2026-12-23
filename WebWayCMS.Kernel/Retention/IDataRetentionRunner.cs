namespace WebWayCMS.Retention;

/// <summary>Runs every <c>IDataRetentionRule</c> once (the admin host's <see cref="DataRetentionService"/> calls it regularly).</summary>
public interface IDataRetentionRunner
{
    /// <summary>Runs each rule that keeps data for a limited time; returns how many items went in all.</summary>
    Task<int> RunOnceAsync(CancellationToken ct = default);
}
