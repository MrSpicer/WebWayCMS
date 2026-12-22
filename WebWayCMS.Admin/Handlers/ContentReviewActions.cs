using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Review;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// The review actions an edit form offers: for a type that needs approval (<see cref="IContentReviewPolicy"/>), or a draft
/// already in review, each action the gate would allow the user on the item's current draft. Each is still checked when posted.
/// </summary>
public static class ContentReviewActions
{
    public static async Task<ContentReviewOffer> ForAsync(
        IServiceProvider services, string contentType, Guid? nodeId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var lifecycle = services.GetService<IContentLifecycle>();
        if (lifecycle == null)
            return ContentReviewOffer.None;

        var requires = services.GetService<IContentReviewPolicy>()?.RequiresApproval(contentType) == true;
        ContentVersionState? state = null;
        if (nodeId is { } node && services.GetService<IContentAncestry>() is { } ancestry)
        {
            var variant = services.GetService<IContentVariantScope>()?.Current ?? ContentVariant.Default;
            state = (await ancestry.DescribeAsync(node, variant, ct)).State;
        }
        var inReview = state is ContentVersionState.InReview or ContentVersionState.Approved;
        if (!requires && !inReview)
            return ContentReviewOffer.None;

        async Task<bool> AllowsAsync(ContentLifecycleAction action, bool onTheDraft = true)
            => (await lifecycle.AuthorizeAsync(new ContentOperation(action, contentType, onTheDraft ? nodeId : null), ct)).Allowed;

        return new ContentReviewOffer(
            Submit: requires && await AllowsAsync(ContentLifecycleAction.Submit),
            Approve: nodeId != null && state is ContentVersionState.Draft or ContentVersionState.InReview
                     && await AllowsAsync(ContentLifecycleAction.Approve),
            Reject: inReview && await AllowsAsync(ContentLifecycleAction.Reject),
            // Save and Publish publishes the new Draft the save starts, so the gate is asked about a draft not yet saved (which
            // only a system Admin may publish of a type that needs approval).
            HidePublish: requires && !await AllowsAsync(ContentLifecycleAction.Publish, onTheDraft: false));
    }
}
