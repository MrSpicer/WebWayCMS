using WebWayCMS.Data.Models;
using WebWayCMS.Mapping;

namespace WebWayCMS.Models.Article;

public sealed class ArticleMappingProfile : Profile
{
    public ArticleMappingProfile()
    {
        CreateMap<ArticleDTO, ArticleViewModel>(s => new ArticleViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = s.Version.Slug ?? string.Empty,
            Body = s.Body ?? string.Empty,
            Summary = s.Summary ?? string.Empty,
            AuthorName = s.AuthorName ?? string.Empty,
            ArticleListId = s.Version.TargetOf(ArticleModel.ListRelation) ?? Guid.Empty,
            IsPublished = s.Version.State == ContentVersionState.Published,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        // ArticleListId is a [ContentRelation]: the mapper's relation step fills it (and writes it back).
        CreateMap<ArticleDTO, ArticleUpsertViewModel>(s => new ArticleUpsertViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = System.Net.WebUtility.UrlDecode(s.Version.Slug) ?? string.Empty,
            Body = s.Body ?? string.Empty,
            Summary = s.Summary ?? string.Empty,
            AuthorName = s.AuthorName ?? string.Empty,
            IsPublished = s.Version.State == ContentVersionState.Published,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<ArticleDTO, ArticleItemViewModel>(s => new ArticleItemViewModel
        {
            NodeId = s.Version.Node.Id,
            Title = s.Version.Title ?? string.Empty,
            Slug = s.Version.Slug ?? string.Empty,
            AuthorName = s.AuthorName ?? string.Empty,
            IsPublished = s.Version.State == ContentVersionState.Published,
            ArticleListId = s.Version.TargetOf(ArticleModel.ListRelation) ?? Guid.Empty,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<ArticleUpsertViewModel, ArticleDTO>(s => new ArticleDTO
        {
            Body = s.Body ?? string.Empty,
            AuthorName = s.AuthorName ?? string.Empty,
            Summary = s.Summary ?? string.Empty,
            Version = ContentVersionMapping.NewVersion(s)
        });

        // ArticleList mappings
        CreateMap<ArticleListDTO, ArticleListUpsertViewModel>(s => new ArticleListUpsertViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = s.Version.Slug ?? string.Empty,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<ArticleListUpsertViewModel, ArticleListDTO>(s => new ArticleListDTO
        {
            Version = ContentVersionMapping.NewVersion(s)
        });

        CreateMap<ArticleListDTO, ArticleListItemViewModel>(s => new ArticleListItemViewModel
        {
            NodeId = s.Version.Node.Id,
            Title = s.Version.Title ?? string.Empty,
            Slug = s.Version.Slug ?? string.Empty,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });
    }
}
