using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;

namespace WebWayCMS.Data.Tests;

[TestFixture]
public class HiddenContentExtensionsTests
{
    private static ContentBlockDTO Block(bool hidden) => new() { Version = new ContentVersion { Node = new ContentNode { IsHidden = hidden } } };

    [Test]
    public void WithoutHidden_KeepsTheOthersInOrder()
    {
        var (first, last) = (Block(false), Block(false));

        Assert.That(new[] { first, Block(true), last }.WithoutHidden(), Is.EqualTo(new[] { first, last }));
    }

    [Test]
    public void IsHidden_WithoutTheNode_IsFalse()
    {
        var block = Block(false);
        block.Version.Node = null!;

        Assert.That((block.IsHidden(), Block(true).IsHidden()), Is.EqualTo((false, true)));
        Assert.That(() => ((ContentBlockDTO)null!).IsHidden(), Throws.ArgumentNullException);
    }

    [Test]
    public void WithoutHidden_Null_Throws()
        => Assert.That(() => ((IEnumerable<ContentBlockDTO>)null!).WithoutHidden(), Throws.ArgumentNullException);
}
