using NUnit.Framework;

using WebWayCMS.Attributes;

namespace WebWayCMS.Forms.Tests;

[TestFixture]
public class RelationPropertiesSetTargetsTests
{
    public sealed class Targets
    {
        [ContentRelation("faqs")] public Guid Required { get; set; }
        [ContentRelation("faqs")] public Guid? Optional { get; set; } = Guid.NewGuid();
        [ContentRelation("faqs")] public List<Guid> Many { get; set; } = [];
        [ContentRelation("faqs")] public Guid[] Array { get; set; } = [];
    }

    private static RelationPropertyInfo Relation(string name)
        => RelationProperties.Describe(typeof(Targets)).Single(r => r.Name == name);

    [Test]
    public void SetTargets_Single_TakesFirst_LeavesOthersAlone()
    {
        var model = new Targets();
        var optional = model.Optional;
        var a = Guid.NewGuid();

        RelationProperties.SetTargets(model, Relation(nameof(Targets.Required)), [a, Guid.NewGuid()]);

        Assert.Multiple(() =>
        {
            Assert.That(model.Required, Is.EqualTo(a));
            Assert.That(model.Optional, Is.EqualTo(optional));
        });
    }

    [Test]
    public void SetTargets_Empty_ClearsSingle()
    {
        var model = new Targets { Required = Guid.NewGuid() };

        RelationProperties.SetTargets(model, Relation(nameof(Targets.Required)), []);
        RelationProperties.SetTargets(model, Relation(nameof(Targets.Optional)), []);

        Assert.Multiple(() =>
        {
            Assert.That(model.Required, Is.EqualTo(Guid.Empty));
            Assert.That(model.Optional, Is.Null);
        });
    }

    [Test]
    public void SetTargets_Many_TakesAllInOrder()
    {
        var model = new Targets();
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid()];

        RelationProperties.SetTargets(model, Relation(nameof(Targets.Many)), ids);
        RelationProperties.SetTargets(model, Relation(nameof(Targets.Array)), ids);

        Assert.Multiple(() =>
        {
            Assert.That(model.Many, Is.EqualTo(ids));
            Assert.That(model.Array, Is.EqualTo(ids));
        });
    }

    [Test]
    public void SetTargets_NullArguments_Throw()
    {
        var relation = Relation(nameof(Targets.Required));
        Assert.Multiple(() =>
        {
            Assert.That(() => RelationProperties.SetTargets(null!, relation, []), Throws.ArgumentNullException);
            Assert.That(() => RelationProperties.SetTargets(new Targets(), null!, []), Throws.ArgumentNullException);
            Assert.That(() => RelationProperties.SetTargets(new Targets(), relation, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void InheritBinding_Matches_ComparesTypeAndRelation()
    {
        var binding = new InheritBinding("faqs", null);
        Assert.Multiple(() =>
        {
            Assert.That(binding.Matches(new InheritBinding("FAQs", null)), Is.True);
            Assert.That(binding.Matches(new InheritBinding("faqs", "X")), Is.False);
            Assert.That(binding.Matches(new InheritBinding("pages", null)), Is.False);
            Assert.That(binding.Matches(null!), Is.False);
            Assert.That(new WidgetInheritOption(binding, "FAQ").Label, Is.EqualTo("FAQ"));
        });
    }
}
