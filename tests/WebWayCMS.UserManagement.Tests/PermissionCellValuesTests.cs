using NUnit.Framework;

using WebWayCMS.Accounts.Permissions;
using WebWayCMS.Data.Models;
using WebWayCMS.Models.Users;

namespace WebWayCMS.UserManagement.Tests;

[TestFixture]
public class PermissionCellValuesTests
{
    [Test]
    public void Cell_RoundTrips()
    {
        Assert.Multiple(() =>
        {
            foreach (PermissionEffect? effect in new PermissionEffect?[] { null, PermissionEffect.Allow, PermissionEffect.Deny })
            {
                var value = PermissionCellValues.Cell("content.edit", PermissionTargetKind.Field, "pages/title", effect);
                Assert.That(PermissionCellValues.TryParseCell(value),
                    Is.EqualTo(new PermissionCellChange("content.edit", PermissionTargetKind.Field, "pages/title", effect)));
            }
            Assert.That(PermissionCellValues.Cell("*", PermissionTargetKind.Everything, null, PermissionEffect.Deny), Is.EqualTo("*|0||deny"));
            Assert.That(PermissionCellValues.TryParseCell("*|0||"), Is.EqualTo(new PermissionCellChange("*", PermissionTargetKind.Everything, null, null)));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("a|1|b")]
    [TestCase("|1|b|allow")]
    [TestCase("a|x|b|allow")]
    [TestCase("a|99|b|allow")]
    [TestCase("a|-1|b|allow")]
    [TestCase("a|1|b|maybe")]
    public void TryParseCell_NotACell_IsNull(string? value)
        => Assert.That(PermissionCellValues.TryParseCell(value), Is.Null);

    [Test]
    public void TryParseTarget_ReadsAKindAndKey()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PermissionCellValues.TryParseTarget("3|RichText", out var kind, out var key), Is.True);
            Assert.That((kind, key), Is.EqualTo((PermissionTargetKind.Widget, (string?)"RichText")));
            Assert.That(PermissionCellValues.TryParseTarget("0|", out kind, out key), Is.True);
            Assert.That((kind, key), Is.EqualTo((PermissionTargetKind.Everything, (string?)null)));
            Assert.That(PermissionCellValues.TryParseTarget("3", out _, out _), Is.False);
            Assert.That(PermissionCellValues.TryParseTarget(null, out _, out _), Is.False);
        });
    }
}
