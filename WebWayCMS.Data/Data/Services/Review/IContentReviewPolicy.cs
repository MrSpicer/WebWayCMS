namespace WebWayCMS.Data.Services.Review;

/// <summary>
/// Which content types need approval on the current site: an item of such a type is published only from an approved draft.
/// The site setting <see cref="ContentReviewPolicy.SettingKey"/> lists them.
/// </summary>
public interface IContentReviewPolicy
{
    /// <summary>Whether an item of <paramref name="contentType"/> must be approved before it is published.</summary>
    bool RequiresApproval(string contentType);
}
