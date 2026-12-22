using WebWayCMS.Data.Services.Settings;

namespace WebWayCMS.Data.Services.Review;

/// <inheritdoc />
public sealed class ContentReviewPolicy : IContentReviewPolicy
{
    /// <summary>The site setting that lists the content type keys needing approval, separated by commas (e.g. <c>pages,articles</c>).</summary>
    public const string SettingKey = "Review:ApprovalTypes";

    private readonly ISiteSettings? _settings;

    /// <param name="settings">The site's settings; null on a host without them, where no type needs approval.</param>
    public ContentReviewPolicy(ISiteSettings? settings = null)
    {
        _settings = settings;
    }

    public bool RequiresApproval(string contentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        return (_settings?.Get(SettingKey) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(contentType, StringComparer.OrdinalIgnoreCase);
    }
}
