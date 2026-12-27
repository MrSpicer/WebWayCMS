using NSubstitute;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models;

namespace WebWayCMS.ContentDelivery.Tests;

/// <summary>A host's content type, with a field of each kind.</summary>
internal static class TestContent
{
    internal sealed record NoteDTO : IVersionedContent
    {
        public Guid VersionId { get; set; }
        public ContentVersion Version { get; set; } = new();
        public string Body { get; set; } = string.Empty;
        public string Secret { get; set; } = string.Empty;
    }

    internal sealed class NoteForm : BaseContentViewModel
    {
        [FormProperty(Label = "Body text")]
        public string Body { get; set; } = string.Empty;

        [FormProperty(Label = "Secret")]
        [NotDelivered]
        public string Secret { get; set; } = string.Empty;

        /// <summary>Has no column, so there is nothing to deliver.</summary>
        [FormProperty(Label = "Computed")]
        public string Computed { get; set; } = string.Empty;

        [ContentRelation("lists")]
        public Guid? ListId { get; set; }

        [ContentRelation("images")]
        public List<Guid> ImageIds { get; set; } = [];
    }

    public static NoteDTO Note(string title, string culture = "", params ContentRelation[] relations)
    {
        var id = Guid.NewGuid();
        return new NoteDTO
        {
            Body = title + " body", Secret = "hidden",
            Version = new ContentVersion
            {
                NodeId = id, Node = new ContentNode { Id = id }, Title = title, Slug = title.ToLowerInvariant(), Culture = culture,
                CreatedBy = Guid.NewGuid(), ChangeNote = "note", PublishedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                State = ContentVersionState.Published, Relations = [.. relations],
            },
        };
    }

    /// <summary>Everyone may view what is published, but for <paramref name="denied"/>.</summary>
    public static AnonymousFieldAccess Access(params PermissionRuleDTO[] denied)
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.EvaluatorAsync(PermissionSubject.Anonymous, Arg.Any<CancellationToken>())
            .Returns(new PermissionEvaluator(PermissionSubject.Anonymous, new PermissionRuleSet(denied), null, null));
        var ancestry = Substitute.For<IContentAncestry>();
        ancestry.DescribeManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ContentItemFacts>());
        return new AnonymousFieldAccess(permissions, ancestry);
    }

    public static PermissionRuleDTO DenyField(string key) => new()
    {
        RoleName = "Everyone", Permission = ContentPermissions.View, Effect = PermissionEffect.Deny,
        TargetKind = PermissionTargetKind.Field, TargetKey = key,
    };
}
