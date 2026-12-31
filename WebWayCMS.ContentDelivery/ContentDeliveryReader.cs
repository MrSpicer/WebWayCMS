using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.ContentDelivery.Models;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Sites;

namespace WebWayCMS.ContentDelivery;

/// <inheritdoc cref="IContentDeliveryReader"/>
internal sealed class ContentDeliveryReader : IContentDeliveryReader
{
    private readonly IContentTypeRegistry _types;
    private readonly IServiceProvider _services;
    private readonly DeliveredFieldReader _fields;
    private readonly PageDeliveryRules _pages;
    private readonly ISiteContext _site;

    public ContentDeliveryReader(
        IContentTypeRegistry types, IServiceProvider services, DeliveredFieldReader fields, PageDeliveryRules pages, ISiteContext site)
    {
        _types = types ?? throw new ArgumentNullException(nameof(types));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _fields = fields ?? throw new ArgumentNullException(nameof(fields));
        _pages = pages ?? throw new ArgumentNullException(nameof(pages));
        _site = site ?? throw new ArgumentNullException(nameof(site));
    }

    public IReadOnlyList<DeliveredType> GetTypes()
        => _types.All.Where(t => t.IsDelivered).OrderBy(t => t.Key, StringComparer.Ordinal).Select(_fields.Describe).ToList();

    public async Task<DeliveredList?> ListAsync(string type, int skip, int take, CancellationToken ct = default)
    {
        if (Delivered(type) is not { } known)
            return null;
        (skip, take) = ContentPaging.Normalize(skip, take);
        var rows = (await AllAsync(known, ct)).WithoutHidden().ToList();
        return new DeliveredList(await ReadAsync(known, rows.Skip(skip).Take(take).ToList(), ct), skip, take, rows.Count);
    }

    public async Task<DeliveredItem?> GetAsync(string type, Guid id, CancellationToken ct = default)
    {
        if (Delivered(type) is not { } known || await Reader(known).GetAsync(id, ct) is not { } row)
            return null;
        return (await ReadAsync(known, await WithoutHiddenPagesAsync([row], ct), ct)).FirstOrDefault();
    }

    public async Task<DeliveredItem?> GetBySlugAsync(string type, string slug, CancellationToken ct = default)
    {
        if (Delivered(type) is not { } known)
            return null;
        var rows = await AllAsync(known, ct);
        var items = await ReadAsync(known, rows.Where(r => string.Equals(r.Version.Slug, slug, StringComparison.OrdinalIgnoreCase)).ToList(), ct);
        // A slug a visitor may not view must not be confirmed by asking for it.
        return items.FirstOrDefault(i => i.Slug != null);
    }

    private ContentTypeDescriptor? Delivered(string type) => _types.Get(type) is { IsDelivered: true } known ? known : null;

    private IPublishedContentReader Reader(ContentTypeDescriptor type)
        => _services.GetRequiredKeyedService<IPublishedContentReader>(IPublishedContentReader.KeyOf(type.Key));

    private async Task<IReadOnlyList<IVersionedContent>> AllAsync(ContentTypeDescriptor type, CancellationToken ct)
        => await WithoutHiddenPagesAsync(await Reader(type).GetAllAsync(ct), ct);

    private async Task<IReadOnlyList<IVersionedContent>> WithoutHiddenPagesAsync(IReadOnlyList<IVersionedContent> rows, CancellationToken ct)
        => rows is [PageDTO, ..] ? await _pages.DeliveredAsync(rows.Cast<PageDTO>(), ct) : rows;

    private Task<IReadOnlyList<DeliveredItem>> ReadAsync(
        ContentTypeDescriptor type, IReadOnlyList<IVersionedContent> rows, CancellationToken ct)
        => _fields.ReadAsync(type, rows, _site.DefaultCulture(), ct);
}
