using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.Hooks;

/// <summary>
/// Asked by the content store before a draft goes live; it may refuse the publish with a message. Whether the user
/// may publish is a lifecycle guard's question, not this one: a rule looks at the version itself.
/// </summary>
public interface IContentPublishRule
{
    /// <summary>Why <paramref name="draft"/> can't go live now, or null when it can.</summary>
    Task<ContentPublishRefusal?> CheckAsync(ContentVersion draft, CancellationToken ct = default);
}
