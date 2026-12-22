using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Review;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Services.Review;

/// <summary>Opens the new draft through the item type's write handler (<see cref="IContentWriteHandler.OpenDraftForReviewAsync"/>).</summary>
public sealed class ContentDraftOpener : IContentDraftOpener
{
    private readonly CmsDbContext _context;
    private readonly IContentReviewPolicy _review;
    private readonly IServiceProvider _services;

    /// <param name="services">Resolves the write handlers when asked: they depend on the zone service, which depends on this.</param>
    public ContentDraftOpener(CmsDbContext context, IContentReviewPolicy review, IServiceProvider services)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _review = review ?? throw new ArgumentNullException(nameof(review));
        _services = services ?? throw new ArgumentNullException(nameof(services));
    }

    public async Task OpenAsync(Guid nodeId, string note, CancellationToken ct = default)
    {
        var contentType = await _context.Set<ContentNode>().AsNoTracking()
            .Where(n => n.Id == nodeId)
            .Select(n => n.ContentTypeKey)
            .FirstOrDefaultAsync(ct);
        if (string.IsNullOrEmpty(contentType) || !_review.RequiresApproval(contentType))
            return;
        if (_services.GetRequiredService<IContentWriteHandlerRegistry>().GetHandler(contentType) is { } handler)
            await handler.OpenDraftForReviewAsync(nodeId, note, ct);
    }
}
