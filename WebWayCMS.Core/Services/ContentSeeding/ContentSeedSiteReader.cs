using System.Text.Json;

using Microsoft.Extensions.Options;

using Serilog;

using WebWayCMS.Content;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// Reads the <c>site</c> blocks of the content seed documents (see <see cref="ContentSeedSite"/>), in source-name order
/// like the seeder. Registered in both deployment modes, so whichever host boots a fresh database first creates the
/// same site. Reads nothing while seeding is off (<see cref="ContentSeedOptions.Enabled"/>).
/// </summary>
public sealed class ContentSeedSiteReader
{
    private readonly ILogger _logger = Log.ForContext<ContentSeedSiteReader>();
    private readonly IEnumerable<IContentSeedSourceProvider> _providers;
    private readonly ContentSeedOptions _options;

    public ContentSeedSiteReader(IEnumerable<IContentSeedSourceProvider> providers, IOptions<ContentSeedOptions> options)
    {
        _providers = providers ?? throw new ArgumentNullException(nameof(providers));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
    }

    public IReadOnlyList<SiteDefinition> ReadDeclaredSites()
    {
        if (!_options.Enabled)
            return [];

        var declared = new List<SiteDefinition>();
        foreach (var source in _providers.SelectMany(p => p.GetSources()).OrderBy(s => s.Name, StringComparer.Ordinal))
        {
            if (Read(source) is not { } site)
                continue;

            if (site.Id == Guid.Empty)
            {
                _logger.Warning("Content seed '{Source}' declares a site without an id; it is ignored.", source.Name);
                continue;
            }

            declared.Add(new SiteDefinition(site.Id, site.Name, site.Hostnames ?? [], source.Name)
            {
                Cultures = (site.Cultures ?? [])
                    .Select(c => new SiteCultureDefinition(c.Culture ?? string.Empty, c.Default, c.Public ?? true))
                    .ToList()
            });
        }

        return declared;
    }

    // A malformed document is the seeder's to report (it skips it with a warning); here it declares nothing.
    private static ContentSeedSite? Read(ContentSeedSource source)
    {
        try
        {
            return JsonSerializer.Deserialize<ContentSeedDocument>(source.Json, ContentFieldMerger.JsonOptions)?.Site;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
