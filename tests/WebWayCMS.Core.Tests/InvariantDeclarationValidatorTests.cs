using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class InvariantDeclarationValidatorTests
{
    private static FixtureInvariantModel Model(bool missing = false)
        => new(
            Substitute.For<IContentStore<FixtureInvariantDTO>>(),
            new MapperConfiguration(c => c.AddProfile(new FixtureInvariantProfile())).CreateMapper(),
            new ContentWriteServices(
                Substitute.For<IChangeSetScope>(),
                TestSupport.AcceptingBinder(),
                TestSupport.PassThroughDeletes()),
            missing);

    private static IContentWriteHandlerRegistry Registry(params IContentWriteHandler[] handlers)
    {
        var registry = Substitute.For<IContentWriteHandlerRegistry>();
        registry.All.Returns(handlers);
        return registry;
    }

    private static InvariantFieldMap Map() => new([typeof(FixtureInvariantDTO)]);

    [Test]
    public void Validate_AMatchingInvariantMember_Passes()
        => Assert.DoesNotThrow(() => InvariantDeclarationValidator.Validate(Registry(Model()), Map()));

    [Test]
    public void Validate_AnInvariantMemberMissingFromTheDto_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => InvariantDeclarationValidator.Validate(Registry(Model(missing: true)), Map()));
        Assert.That(ex!.Message, Does.Contain("FixtureMissingInvariantUpsertViewModel.Missing"));
    }

    [Test]
    public void Validate_AHandlerThatIsNotAnAdminCrudModel_IsSkipped()
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.CreateEmptyUpsertViewModel().Returns(new FixtureMissingInvariantUpsertViewModel());

        Assert.DoesNotThrow(() => InvariantDeclarationValidator.Validate(Registry(handler), Map()));
    }

    [Test]
    public void Validate_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => InvariantDeclarationValidator.Validate(null!, Map()), Throws.ArgumentNullException);
            Assert.That(() => InvariantDeclarationValidator.Validate(Registry(), null!), Throws.ArgumentNullException);
        });
    }
}
