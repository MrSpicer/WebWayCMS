namespace WebWayCMS.Models.Page;

/// <summary>Public (read-context aware) page reads, used by the site navigation.</summary>
public interface IPageReader
{
    /// <summary>Every page as one URL tree; the admin list pages it, see <see cref="PageAdminHandler.GetAdminPageIndexAsync"/>.</summary>
    Task<PageIndexViewModel> GetPageIndexAsync(CancellationToken ct = default);
}
