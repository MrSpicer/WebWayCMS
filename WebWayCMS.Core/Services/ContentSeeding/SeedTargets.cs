using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>Decides which seed documents belong to the current site (see <see cref="JsonContentSeeder"/>).</summary>
internal sealed class SeedTargets
{
    private readonly bool _severalSites;
    private readonly Guid _currentSiteId;
    private readonly Guid _defaultSiteId;
    private readonly Guid _ignoredDefaultId;

    /// <param name="sites">The installation's sites; null: every document applies.</param>
    public SeedTargets(
        IEnumerable<(ContentSeedSource Source, ContentSeedDocument Document)> documents, ISiteRegistry? sites, ISiteContext? siteContext)
    {
        if (sites == null)
            return;

        _severalSites = true;
        _currentSiteId = (siteContext?.SiteId).GetValueOrDefault();
        _defaultSiteId = sites.DefaultSiteId.GetValueOrDefault();
        var declared = SiteDeclarations.Merge(documents
            .Where(d => d.Document.Site != null)
            .Select(d => ContentSeedSiteReader.ToDefinition(d.Document.Site!, d.Source.Name))
            .ToList());
        // The site step ignores a declared default when the database's default site has another id that no block names;
        // its content is then the existing default site's.
        if (declared.All(s => s.Id != _defaultSiteId))
            _ignoredDefaultId = declared.Where(s => s.IsDefault && !sites.SiteIds.Contains(s.Id)).Select(s => s.Id).FirstOrDefault();
    }

    /// <summary>Whether the document's items apply to the current site.</summary>
    public bool AppliesHere(ContentSeedDocument document)
        => !_severalSites || document.EverySite || IsCurrent(SiteIdOf(document.Site));

    /// <summary>Whether a site block is the current site's. A block the site step refused is no site's.</summary>
    public bool IsCurrentSite(ContentSeedSite site)
        => !_severalSites || IsCurrent(SiteIdOf(site));

    private bool IsCurrent(Guid siteId) => _currentSiteId != Guid.Empty && _currentSiteId == siteId;

    /// <summary>The site a block names; the default one for no block, no id, or a declared default the site step ignored.</summary>
    private Guid SiteIdOf(ContentSeedSite? site)
        => site == null || site.Id == Guid.Empty || site.Id == _ignoredDefaultId ? _defaultSiteId : site.Id;
}
