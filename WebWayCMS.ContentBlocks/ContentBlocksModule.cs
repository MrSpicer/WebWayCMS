using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Services.ContentWriting;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.ContentBlocks.ContentBlocksModule))]

namespace WebWayCMS.ContentBlocks;

/// <summary>Content blocks and the Content Block widget.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class ContentBlocksModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(ContentBlocksModule).Assembly);
        cms.AddMappingProfile(new ContentBlockMappingProfile());
        cms.AddMigrationsContext<ContentBlocksMigrationsDbContext>(ContentBlocksMigrationsDbContext.HistoryTable);
        cms.AddContentType<ContentBlockDTO>("contentblocks", "Content Block", "Content Blocks");
        services.AddContentWriteHandler<ContentBlockModel>();
        services.AddScoped<IContentBlockReader, ContentBlockReader>();

        if (cms.HostKind != CmsHostKinds.Admin)
            return;

        services.AddAdminCrudHandler<ContentBlockAdminHandler>();
    }
}
