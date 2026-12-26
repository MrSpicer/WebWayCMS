using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Retention;

namespace WebWayCMS.Retention;

/// <summary>Checks the <c>DataRetention</c> section at startup: a positive interval, and whole, non-negative days.</summary>
public sealed class DataRetentionOptionsValidator : IValidateOptions<DataRetentionOptions>
{
    public ValidateOptionsResult Validate(string? name, DataRetentionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.Interval <= TimeSpan.Zero
            || options.Invalid.Contains(DataRetentionOptions.IntervalKey, StringComparer.OrdinalIgnoreCase))
            failures.Add($"{DataRetentionOptions.SectionName}:{DataRetentionOptions.IntervalKey} must be a time span more than zero, e.g. 06:00:00.");
        if (options.Invalid.Contains(DataRetentionOptions.EnabledKey, StringComparer.OrdinalIgnoreCase))
            failures.Add($"{DataRetentionOptions.SectionName}:{DataRetentionOptions.EnabledKey} must be true or false.");
        string[] settings = [DataRetentionOptions.IntervalKey, DataRetentionOptions.EnabledKey];
        failures.AddRange(options.Invalid
            .Where(key => !settings.Contains(key, StringComparer.OrdinalIgnoreCase))
            .Concat(options.Days.Where(d => d.Value < 0).Select(d => d.Key))
            .Select(key => $"{DataRetentionOptions.SectionName}:{key} must be a whole number of days, 0 or more (0 keeps forever)."));
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
