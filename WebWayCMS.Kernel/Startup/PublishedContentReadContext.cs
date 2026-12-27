using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Startup;

/// <summary>
/// The rendering-only read context. Hard-codes <see cref="ContentReadMode.Published"/> so a
/// rendering-only host is physically incapable of serving a draft. The variant chain is resolved once per marked culture
/// (<see cref="CmsRequestCulture"/>): the route transformer marks it before the first read, an endpoint may mark another later
/// (the delivery API's <c>?culture=</c>). A read with no HttpContext (a cache factory off the request's flow) keeps the chain.
/// </summary>
internal sealed class PublishedContentReadContext : IContentReadContext
{
    private readonly IContentVariantResolver _resolver;
    private readonly IHttpContextAccessor? _http;
    private ContentVariantChain? _variants;
    private string? _memoCulture;

    public PublishedContentReadContext(IContentVariantResolver? resolver = null, IHttpContextAccessor? http = null)
    {
        _resolver = resolver ?? new DefaultContentVariantResolver();
        _http = http;
    }

    public ContentReadMode Mode => ContentReadMode.Published;

    public string Culture => Variants.Entries[0].Culture;

    public string Segment => Variants.Entries[0].Segment;

    public ContentVariantChain Variants
    {
        get
        {
            var request = _http?.HttpContext;
            var culture = request == null ? _memoCulture : request.Items[CmsRequestCulture.ItemKey] as string;
            if (_variants != null && culture == _memoCulture)
                return _variants;
            _memoCulture = culture;
            return _variants = _resolver.Resolve();
        }
    }
}
