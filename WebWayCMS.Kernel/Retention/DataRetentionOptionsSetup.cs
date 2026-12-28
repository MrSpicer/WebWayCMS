using System.Globalization;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

using WebWayCMS.Data.Services.Retention;

namespace WebWayCMS.Retention;

/// <summary>Reads the <c>DataRetention</c> section: <c>Interval</c>, <c>Enabled</c>, and every other key as a rule's days.</summary>
public sealed class DataRetentionOptionsSetup : IConfigureOptions<DataRetentionOptions>
{
    private readonly IConfiguration _configuration;

    public DataRetentionOptionsSetup(IConfiguration configuration)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    public void Configure(DataRetentionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        foreach (var setting in _configuration.GetSection(DataRetentionOptions.SectionName).GetChildren())
        {
            if (string.Equals(setting.Key, DataRetentionOptions.IntervalKey, StringComparison.OrdinalIgnoreCase))
            {
                if (TimeSpan.TryParse(setting.Value, CultureInfo.InvariantCulture, out var interval))
                    options.Interval = interval;
                else
                    options.Invalid.Add(setting.Key);
            }
            else if (string.Equals(setting.Key, DataRetentionOptions.EnabledKey, StringComparison.OrdinalIgnoreCase))
            {
                if (bool.TryParse(setting.Value, out var enabled))
                    options.Enabled = enabled;
                else
                    options.Invalid.Add(setting.Key);
            }
            else if (int.TryParse(setting.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days))
            {
                options.Days[setting.Key] = days;
            }
            else
            {
                options.Invalid.Add(setting.Key);
            }
        }
    }
}
