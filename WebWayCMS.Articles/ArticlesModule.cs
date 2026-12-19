using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Interfaces;
using WebWayCMS.Models.Article;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Widgets.ViewComponents;

[assembly: WebWayCMS.WebWayCmsModule(typeof(WebWayCMS.Articles.ArticlesModule))]

namespace WebWayCMS.Articles;

/// <summary>Articles and article lists, and the Article widget.</summary>
[ExcludeFromCodeCoverage(Justification = "Registration only; validated by running a host.")]
public sealed class ArticlesModule : IWebWayCmsModule
{
    public void Configure(IWebWayCmsBuilder cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        var services = cms.Services;
        cms.AddApplicationAssembly(typeof(ArticlesModule).Assembly);
        cms.AddMappingProfile(new ArticleMappingProfile());
        cms.AddMigrationsContext<ArticlesMigrationsDbContext>(ArticlesMigrationsDbContext.HistoryTable);
        cms.AddContentType<ArticleDTO>("articles", "Article", "Articles");
        cms.AddContentType<ArticleListDTO>("articlelists", "Article List", "Article Lists");
        services.AddContentWriteHandler<ArticleListModel>();
        services.AddContentWriteHandler<ArticleModel>();
        services.AddScoped<IArticleReader, ArticleReader>();
        // The Article widget owns its {slug} route (registered when its page publishes).
        services.AddScoped<ArticleViewComponent>();
        services.AddScoped<IRoutableViewComponent>(sp => sp.GetRequiredService<ArticleViewComponent>());

        if (cms.HostKind != CmsHostKinds.Admin)
            return;

        services.AddAdminCrudHandler<ArticleListAdminHandler>();
        services.AddAdminCrudHandler<ArticleAdminHandler>();
    }
}
