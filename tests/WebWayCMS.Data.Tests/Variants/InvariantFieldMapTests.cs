using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Variants;

[TestFixture]
public class InvariantFieldMapTests
{
    private sealed class InvariantDto : IVersionedContent
    {
        public Guid VersionId { get; set; }
        public ContentVersion Version { get; set; } = new();

        [Invariant]
        public string BlobHash { get; set; } = string.Empty;

        public string AltText { get; set; } = string.Empty;
    }

    private sealed class NoInvariantDto
    {
        public string Value { get; set; } = string.Empty;
    }

    private sealed class ReadOnlyInvariantDto
    {
        [Invariant]
        public string Value { get; } = "x";
    }

    private sealed class WriteOnlyInvariantDto
    {
        [Invariant]
        public string Value { set { } }
    }

    private sealed class InvariantView
    {
        public string BlobHash { get; set; } = string.Empty;

        public string AltText { get; set; } = string.Empty;
    }

    private sealed class UnrelatedView
    {
        public string Other { get; set; } = string.Empty;
    }

    [Test]
    public void Constructor_CollectsTheInvariantMembersAndSkipsTypesWithoutAny()
    {
        var map = new InvariantFieldMap([typeof(InvariantDto), typeof(NoInvariantDto)]);

        Assert.Multiple(() =>
        {
            Assert.That(map.HasInvariants(typeof(InvariantDto)), Is.True);
            Assert.That(map.MembersOf(typeof(InvariantDto)).Select(p => p.Name), Is.EqualTo(["BlobHash"]));
            Assert.That(map.IsInvariant(typeof(InvariantDto), "BlobHash"), Is.True);
            Assert.That(map.IsInvariant(typeof(InvariantDto), "altText"), Is.False);
            Assert.That(map.HasInvariants(typeof(NoInvariantDto)), Is.False);
        });
    }

    [Test]
    public void UnknownType_HasNoInvariantMembers()
    {
        var map = InvariantFieldMap.Empty;

        Assert.Multiple(() =>
        {
            Assert.That(map.HasInvariants(typeof(InvariantDto)), Is.False);
            Assert.That(map.MembersOf(typeof(InvariantDto)), Is.Empty);
            Assert.That(map.IsInvariant(typeof(InvariantDto), "BlobHash"), Is.False);
        });
    }

    [Test]
    public void Constructor_NullTypes_Throws()
        => Assert.That(() => new InvariantFieldMap(null!), Throws.ArgumentNullException);

    [Test]
    public void Constructor_InvariantMemberWithoutASetter_Throws()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new InvariantFieldMap([typeof(ReadOnlyInvariantDto)]),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("public getter and setter"));
            Assert.That(() => new InvariantFieldMap([typeof(WriteOnlyInvariantDto)]),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("public getter and setter"));
        });
    }

    [Test]
    public void FromRegistry_UsesEveryRegisteredContentType()
    {
        var registry = Substitute.For<IContentTypeRegistry>();
        registry.All.Returns([new ContentTypeDescriptor("members", typeof(InvariantDto))]);

        var map = InvariantFieldMap.FromRegistry(registry);

        Assert.Multiple(() =>
        {
            Assert.That(map.HasInvariants(typeof(InvariantDto)), Is.True);
            Assert.That(() => InvariantFieldMap.FromRegistry(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void CopyInvariants_CopiesOnlyTheInvariantMembers()
    {
        var map = new InvariantFieldMap([typeof(InvariantDto)]);
        var source = new InvariantDto { BlobHash = "default", AltText = "default alt" };
        var destination = new InvariantDto { BlobHash = "variant", AltText = "variant alt" };

        map.CopyInvariants(typeof(InvariantDto), source, destination);

        Assert.Multiple(() =>
        {
            Assert.That(destination.BlobHash, Is.EqualTo("default"));
            Assert.That(destination.AltText, Is.EqualTo("variant alt"));
        });
    }

    [Test]
    public void CopyInvariants_NullArguments_Throw()
    {
        var map = new InvariantFieldMap([typeof(InvariantDto)]);

        Assert.Multiple(() =>
        {
            Assert.That(() => map.CopyInvariants(typeof(InvariantDto), null!, new InvariantDto()), Throws.ArgumentNullException);
            Assert.That(() => map.CopyInvariants(typeof(InvariantDto), new InvariantDto(), null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void CopyToView_CopiesMatchingMembersAndSkipsOthers()
    {
        var map = new InvariantFieldMap([typeof(InvariantDto)]);
        var source = new InvariantDto { BlobHash = "default" };
        var view = new InvariantView { BlobHash = "variant" };

        map.CopyToView(source, view);

        Assert.That(view.BlobHash, Is.EqualTo("default"));
        Assert.That(view.AltText, Is.Empty);
        Assert.DoesNotThrow(() => map.CopyToView(source, new UnrelatedView()));
    }

    [Test]
    public void CopyToView_NullArguments_Throw()
    {
        var map = new InvariantFieldMap([typeof(InvariantDto)]);

        Assert.Multiple(() =>
        {
            Assert.That(() => map.CopyToView(null!, new InvariantView()), Throws.ArgumentNullException);
            Assert.That(() => map.CopyToView(new InvariantDto(), null!), Throws.ArgumentNullException);
        });
    }
}
