using NUnit.Framework;

using WebWayCMS.Admin.Variants;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class VariantStartingContentTests
{
    [Test]
    public void Blank_EmptiesTheTranslatableTextOnly()
    {
        var vm = new VariantStartUpsert { NodeId = Guid.NewGuid() };
        var nodeId = vm.NodeId;

        VariantStartingContent.Blank(vm, ["code"]);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Title, Is.Empty);
            Assert.That(vm.Body, Is.Empty);
            Assert.That(vm.Code, Is.EqualTo("shared"), "a default-owned field is kept");
            Assert.That(vm.Count, Is.EqualTo(3));
            Assert.That(vm.BlobHash, Is.EqualTo("hash"), "a picker's text value is not translatable text");
            Assert.That(vm.NodeId, Is.EqualTo(nodeId));
        });
    }

    [Test]
    public void Blank_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => VariantStartingContent.Blank(null!, []), Throws.ArgumentNullException);
            Assert.That(() => VariantStartingContent.Blank(new VariantStartUpsert(), null!), Throws.ArgumentNullException);
        });
    }
}
