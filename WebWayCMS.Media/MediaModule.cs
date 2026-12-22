using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using WebWayCMS.Admin.Slots;
using WebWayCMS.Caching;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Forms.Localization;
using WebWayCMS.Mcp;
using WebWayCMS.Media.Localization;
using WebWayCMS.Models.Image;
using WebWayCMS.Pages;
using WebWayCMS.Services.ContentSeeding;
using WebWayCMS.Services.ContentWriting;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Media.MediaModule))]

namespace WebWayCMS.Media;

/// <summary>Images: the content type, the media library and its upload API, <c>/media</c>, the image picker, pages' social images and the Image widget.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class MediaModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(MediaModule).Assembly);
        cms.AddMappingProfile(new ImageMappingProfile());
        cms.AddMigrationsContext<MediaMigrationsDbContext>(MediaMigrationsDbContext.HistoryTable);
        cms.AddContentType<ImageDTO>("images", "Image", "Images", WebWayCMS.Data.Services.ContentTypes.ContentTypeScope.Tenant);
        services.AddContentWriteHandler<ImageModel>();
        services.AddScoped<IImageReader, ImageReader>();

        services.Configure<MediaOptions>(cms.Configuration.GetSection(MediaOptions.SectionName));
        services.AddSiteOptions<MediaOptions>(MediaOptions.SectionName);
        services.TryAddScoped<IMediaBlobStore, MediaBlobStore>();
        services.AddScoped<IMediaLibrary, MediaLibrary>();
        services.AddScoped<IMediaAccess, MediaAccess>();
        services.AddScoped<IMediaSummarySource>(sp => sp.GetRequiredService<IMediaLibrary>());
        services.AddScoped<ISocialImageSource, ImageSocialImageSource>();
        // Lets a seed file ship an image beside it via an @media:{path} token.
        services.AddScoped<ISeedMediaResolver>(sp => new SeedMediaResolver(
            sp.GetRequiredService<IMediaLibrary>(),
            sp.GetRequiredService<IOptions<MediaOptions>>().Value.MaxUploadBytes,
            sp.GetService<ISiteSettings>()));
        // Immutable bytes with their own ETag.
        services.Configure<UncachedPathOptions>(o => o.Paths.Add(MediaUrl.BasePath));

        if (cms.HostKind != CmsHostKinds.Admin)
            return;

        services.AddAdminCrudHandler<ImageAdminHandler>();
        services.AddAdminSlot<MediaPickerSlotViewComponent>(AdminSlot.FormScripts);
        services.AddSingleton(new CmsScriptTexts(MediaScriptTexts.Keys));
        services.AddMcpToolset<MediaToolset>();
    }
}
