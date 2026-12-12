using WebWayCMS.Data.Models;
using WebWayCMS.Mapping;
using WebWayCMS.Models;
using WebWayCMS.Models.Article;
using WebWayCMS.Models.CMSRoute;
using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Models.Image;
using WebWayCMS.Models.Page;
using WebWayCMS.Models.PageLayout;
using WebWayCMS.Models.Route;

namespace WebWayCMS.Data;

public sealed class MappingProfile : Profile
{
    public MappingProfile()
    {
        // ContentBlock mappings
        CreateMap<ContentBlockDTO, ContentBlockViewModel>(s => new ContentBlockViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = s.Version.Slug ?? string.Empty,
            Content = s.Content ?? string.Empty,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<ContentBlockDTO, ContentBlockUpsertViewModel>(s => new ContentBlockUpsertViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = System.Net.WebUtility.UrlDecode(s.Version.Slug) ?? string.Empty,
            Content = s.Content ?? string.Empty,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<ContentBlockUpsertViewModel, ContentBlockDTO>(s => new ContentBlockDTO
        {
            Content = s.Content ?? string.Empty,
            Version = NewVersion(s)
        });

        CreateMap<ContentBlockDTO, ContentBlockItemViewModel>(s => new ContentBlockItemViewModel
        {
            NodeId = s.Version.Node.Id,
            Title = s.Version.Title ?? string.Empty,
            Slug = s.Version.Slug ?? string.Empty,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        // Page layout mappings
        CreateMap<PageLayoutDTO, PageLayoutUpsertViewModel>(s => new PageLayoutUpsertViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = System.Net.WebUtility.UrlDecode(s.Version.Slug) ?? string.Empty,
            ViewName = s.ViewName ?? string.Empty,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<PageLayoutUpsertViewModel, PageLayoutDTO>(s => new PageLayoutDTO
        {
            ViewName = (s.ViewName ?? string.Empty).Trim(),
            Version = NewVersion(s)
        });

        // Image mappings
        CreateMap<ImageDTO, ImageViewModel>(s => new ImageViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = s.Version.Slug ?? string.Empty,
            BlobHash = s.BlobHash ?? string.Empty,
            AltText = s.AltText ?? string.Empty,
            Caption = s.Caption,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<ImageDTO, ImageUpsertViewModel>(s => new ImageUpsertViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = System.Net.WebUtility.UrlDecode(s.Version.Slug) ?? string.Empty,
            BlobHash = s.BlobHash ?? string.Empty,
            AltText = s.AltText ?? string.Empty,
            Caption = s.Caption,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<ImageUpsertViewModel, ImageDTO>(s => new ImageDTO
        {
            BlobHash = s.BlobHash ?? string.Empty,
            AltText = s.AltText ?? string.Empty,
            Caption = s.Caption,
            Version = NewVersion(s)
        });

        CreateMap<ImageDTO, ImageItemViewModel>(s => new ImageItemViewModel
        {
            NodeId = s.Version.Node.Id,
            Title = s.Version.Title ?? string.Empty,
            Slug = s.Version.Slug ?? string.Empty,
            BlobHash = s.BlobHash ?? string.Empty,
            AltText = s.AltText ?? string.Empty,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        // Article mappings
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
            Version = NewVersion(s)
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
            Version = NewVersion(s)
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

        // Page mappings
        CreateMap<PageDTO, PageUpsertViewModel>(s => new PageUpsertViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title ?? string.Empty,
            Slug = System.Net.WebUtility.UrlDecode(s.Version.Slug) ?? string.Empty,
            ConfigurationJson = s.ConfigurationJson ?? "{}",
            ViewName = s.ViewName,
            ControllerName = s.ControllerName,
            PublicationDate = s.Version.PublishStartUtc,
            PublicationEndDate = s.Version.PublishEndUtc,
            IsHidden = s.Version.Node.IsHidden,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        CreateMap<PageUpsertViewModel, PageDTO>(s => new PageDTO
        {
            ConfigurationJson = s.ConfigurationJson ?? "{}",
            ViewName = s.ViewName,
            ControllerName = s.ControllerName ?? string.Empty,
            Version = NewVersion(s)
        });

        CreateMap<PageDTO, PageItemViewModel>(s => new PageItemViewModel
        {
            NodeId = s.Version.Node.Id,
            Title = s.Version.Title ?? string.Empty,
            IsPublished = s.Version.State == ContentVersionState.Published,
            CreationDate = s.Version.Node.CreatedUtc,
            ModificationDate = s.Version.CreatedUtc
        });

        // Route item mappings
        CreateMap<RouteDTO, RouteUpsertViewModel>(s => new RouteUpsertViewModel
        {
            NodeId = s.Version.Node.Id,
            ExpectedVersionNumber = s.Version.VersionNumber,
            IsPublished = s.Version.State == ContentVersionState.Published,
            Mode = s.Mode,
            Pattern = s.Pattern,
            NavigationName = s.NavigationName,
            Order = s.Order
        });

        CreateMap<RouteUpsertViewModel, RouteDTO>(s => new RouteDTO
        {
            Mode = s.Mode,
            Pattern = s.Pattern ?? string.Empty,
            NavigationName = s.NavigationName,
            Order = s.Order,
            Version = new ContentVersion
            {
                Node = new ContentNode { Id = s.NodeId ?? Guid.Empty },
                Title = s.NavigationName ?? s.Pattern ?? string.Empty,
                Slug = string.Empty
            }
        });

        // CMSRoute mappings (routes are not versioned)
        CreateMap<CMSRouteDTO, CMSRouteUpsertViewModel>(s => new CMSRouteUpsertViewModel
        {
            Id = s.Id,
            OwningContentNodeId = s.OwningContentNodeId,
            Pattern = s.Pattern ?? string.Empty,
            NavigationName = s.NavigationName,
            DefaultsJson = s.DefaultsJson ?? "{}",
            ConstraintsJson = s.ConstraintsJson ?? "{}",
            DataTokensJson = s.DataTokensJson ?? "{}",
            Order = s.Order,
            OwningContentType = s.OwningContentType,
            IsReserved = s.IsReserved
        });

        CreateMap<CMSRouteUpsertViewModel, CMSRouteDTO>(s => new CMSRouteDTO
        {
            Id = s.Id ?? Guid.Empty,
            OwningContentNodeId = s.OwningContentNodeId,
            Pattern = s.Pattern ?? string.Empty,
            NavigationName = s.NavigationName,
            DefaultsJson = s.DefaultsJson ?? "{}",
            ConstraintsJson = s.ConstraintsJson ?? "{}",
            DataTokensJson = s.DataTokensJson ?? "{}",
            Order = s.Order,
            OwningContentType = s.OwningContentType,
            IsReserved = s.IsReserved
        });
    }

    private static ContentVersion NewVersion(BaseContentViewModel s)
        => new()
        {
            Node = new ContentNode
            {
                Id = s.NodeId ?? Guid.Empty,
                IsHidden = s.IsHidden
            },
            Title = s.Title ?? string.Empty,
            Slug = s.Slug ?? string.Empty,
            PublishStartUtc = PubDate(s),
            PublishEndUtc = PubEnd(s)
        };

    private static DateTime? PubDate(BaseContentViewModel s)
        => s.PublicationDate.HasValue
            ? DateTime.SpecifyKind(s.PublicationDate.Value, DateTimeKind.Utc)
            : null;

    private static DateTime? PubEnd(BaseContentViewModel s)
        => s.PublicationEndDate.HasValue
            ? DateTime.SpecifyKind(s.PublicationEndDate.Value, DateTimeKind.Utc)
            : null;
}
