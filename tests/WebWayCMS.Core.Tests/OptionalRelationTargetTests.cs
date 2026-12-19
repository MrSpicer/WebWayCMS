using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Controllers;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Forms;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

/// <summary>A relation may opt in to pointing at a type no installed module provides.</summary>
[TestFixture]
public class OptionalRelationTargetTests
{
    private sealed class Optional
    {
        [ContentRelation("images", TargetOptional = true)]
        public Guid? Image { get; set; }
    }

    private sealed class OptionalContainment
    {
        [ContentRelation("images", Kind = ContentRelationKind.Containment, TargetOptional = true)]
        public Guid? Image { get; set; }
    }

    private sealed class OptionalRequired
    {
        [ContentRelation("images", Required = true, TargetOptional = true)]
        public Guid Image { get; set; }
    }

    private static ContentRelationRegistry Registry(object model)
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns("notes");
        handler.CreateEmptyUpsertViewModel().Returns(model);
        return new ContentRelationRegistry(new HandlerRegistryStub([handler]),
            contentTypes: new ContentTypeRegistry([new ContentTypeDescriptor("notes", typeof(PageDTO))]));
    }

    [Test]
    public void Validate_OptionalTargetNotInstalled_Passes()
        => Assert.That(() => Registry(new Optional()).Validate(), Throws.Nothing);

    [TestCase(typeof(OptionalContainment), "containment may not set")]
    [TestCase(typeof(OptionalRequired), "may not set TargetOptional")]
    public void Validate_OptionalWhereItCannotBe_Throws(Type model, string message)
        => Assert.That(() => Registry(Activator.CreateInstance(model)!).Validate(),
            Throws.InvalidOperationException.With.Message.Contains(message));

    [Test]
    public void TheSocialImage_MayPointAtAMissingType_ThePageLayoutMayNot()
    {
        var relations = RelationProperties.Describe(typeof(PageConfiguration)).ToDictionary(r => r.Name, r => r.Attribute.TargetOptional);

        Assert.Multiple(() =>
        {
            Assert.That(relations[nameof(PageConfiguration.SocialImageNodeId)], Is.True);
            Assert.That(relations[nameof(PageConfiguration.PageLayoutNodeId)], Is.False);
        });
    }

    [Test]
    public void InstalledRelationTargets_AnswersByKeyOrSingular()
    {
        var targets = new InstalledRelationTargets(new ContentTypeRegistry([new ContentTypeDescriptor("images", typeof(PageDTO))]));

        Assert.Multiple(() =>
        {
            Assert.That(targets.IsInstalled("images"), Is.True);
            Assert.That(targets.IsInstalled("image"), Is.True);
            Assert.That(targets.IsInstalled("articles"), Is.False);
            Assert.That(() => new InstalledRelationTargets(null!), Throws.ArgumentNullException);
        });
    }
}
