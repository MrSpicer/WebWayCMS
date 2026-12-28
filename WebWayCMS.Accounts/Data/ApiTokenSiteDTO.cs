namespace WebWayCMS.Data.Models;

/// <summary>Optional restriction of an API token to listed sites. Without rows the token works wherever its user has
/// grants, on the site of the request's host.</summary>
public record ApiTokenSiteDTO
{
    public Guid TokenId { get; set; }

    public Guid SiteId { get; set; }
}
