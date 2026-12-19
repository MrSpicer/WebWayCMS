using WebWayCMS.Data.Models;
using WebWayCMS.Mapping;

namespace WebWayCMS.Models.ContentBlock;

public sealed class ContentBlockMappingProfile : Profile
{
    public ContentBlockMappingProfile()
    {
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
            Version = ContentVersionMapping.NewVersion(s)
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
    }
}
