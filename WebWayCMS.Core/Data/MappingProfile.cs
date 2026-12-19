using WebWayCMS.Data.Models;
using WebWayCMS.Mapping;
using WebWayCMS.Models;
using WebWayCMS.Models.CMSRoute;
using WebWayCMS.Models.Page;
using WebWayCMS.Models.PageLayout;
using WebWayCMS.Models.Route;

namespace WebWayCMS.Data;

public sealed class MappingProfile : Profile
{
    public MappingProfile()
    {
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
            Version = ContentVersionMapping.NewVersion(s)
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
            Version = ContentVersionMapping.NewVersion(s)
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
}
