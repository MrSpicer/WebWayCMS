using NUnit.Framework;

using WebWayCMS.Controllers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class InvariantConfigRelationsTests
{
    [Test]
    public void Of_PageConfiguration_ListsThePageLayoutRelation()
        => Assert.That(InvariantConfigRelations.Of(typeof(PageDTO), typeof(PageConfiguration)),
            Is.EqualTo(new[] { new InvariantRelation(typeof(PageDTO), "config.PageLayoutNodeId") }));

    [Test]
    public void Of_ADerivedConfiguration_InheritsThePageLayoutRelation()
        => Assert.That(InvariantConfigRelations.Of(typeof(PageDTO), typeof(GenericPageConfiguration))
                .Select(r => r.RelationName),
            Is.EqualTo(new[] { "config.PageLayoutNodeId" }));

    [Test]
    public void Of_ATypeWithoutInvariantRelations_IsEmpty()
        => Assert.That(InvariantConfigRelations.Of(typeof(PageDTO), typeof(object)), Is.Empty);

    [Test]
    public void Of_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => InvariantConfigRelations.Of(null!, typeof(object)), Throws.ArgumentNullException);
            Assert.That(() => InvariantConfigRelations.Of(typeof(PageDTO), null!), Throws.ArgumentNullException);
        });
    }
}
