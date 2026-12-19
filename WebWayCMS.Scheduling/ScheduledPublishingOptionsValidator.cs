using Microsoft.Extensions.Options;

namespace WebWayCMS.Scheduling;

/// <summary>Bounds for <see cref="ScheduledPublishingOptions"/>: a poll interval between 5 seconds and 1 hour.</summary>
public sealed class ScheduledPublishingOptionsValidator : IValidateOptions<ScheduledPublishingOptions>
{
    public static readonly TimeSpan MinPollInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MaxPollInterval = TimeSpan.FromHours(1);

    public ValidateOptionsResult Validate(string? name, ScheduledPublishingOptions options)
        => options.PollInterval < MinPollInterval || options.PollInterval > MaxPollInterval
            ? ValidateOptionsResult.Fail(
                $"{ScheduledPublishingOptions.SectionName}:PollInterval must be between {MinPollInterval} and {MaxPollInterval}.")
            : ValidateOptionsResult.Success;
}
