using WebWayCMS.Data.Models;
using WebWayCMS.Mapping;

namespace WebWayCMS.Core.Tests;

public sealed class FixtureInvariantProfile : Profile
{
    public FixtureInvariantProfile()
    {
        CreateMap<FixtureInvariantUpsertViewModel, FixtureInvariantDTO>(s => new FixtureInvariantDTO
        {
            Code = s.Code,
            Body = s.Body,
            Version = new ContentVersion { Title = s.Title, Node = new ContentNode { Id = s.NodeId ?? Guid.Empty } }
        });
        CreateMap<FixtureInvariantDTO, FixtureInvariantUpsertViewModel>(s => new FixtureInvariantUpsertViewModel
        {
            NodeId = s.Version.NodeId,
            ExpectedVersionNumber = s.Version.VersionNumber,
            Title = s.Version.Title,
            Code = s.Code,
            Body = s.Body
        });
    }
}
