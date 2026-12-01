using System.Text.Json;

using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Services;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services;
using WebWayCMS.Services.Relations;
using WebWayCMS.TagHelpers;

namespace WebWayCMS.Core.Tests.Inheritance;

/// <summary>The configuration form's inherit plumbing: registry handler, dynamic form, the handler DIM, MCP properties.</summary>
[TestFixture]
public class InheritFormTests
{
    private IWidgetRegistry _widgets = null!;
    private ContentZoneRegistryHandler _handler = null!;

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>> Options =
        new Dictionary<string, IReadOnlyList<WidgetInheritOption>>(StringComparer.OrdinalIgnoreCase)
        {
            ["TopicId"] = [new WidgetInheritOption(new InheritBinding("faqs", "FaqTopicId"), "FAQ › FAQ Topic")]
        };

    [SetUp]
    public void SetUp()
    {
        _widgets = InheritanceTestSupport.Widgets();
        _handler = new ContentZoneRegistryHandler(_widgets, Substitute.For<IViewDiscoveryService>());
    }

    [Test]
    public void GetForm_WithOptions_PutsOptionsAndStoredBindingsInViewData()
    {
        var result = (PartialViewResult)_handler.GetForm("Topic",
            "{\"TopicId@inherit\":{\"type\":\"faqs\",\"relation\":\"FaqTopicId\"}}", WidgetDisplayMode.Single, Options, inheritByDefault: true);

        var bindings = (IReadOnlyDictionary<string, InheritBinding>)result.ViewData![FormFieldsTagHelper.InheritBindingsViewDataKey]!;
        Assert.Multiple(() =>
        {
            Assert.That(result.ViewData[FormFieldsTagHelper.InheritOptionsViewDataKey], Is.SameAs(Options));
            Assert.That(bindings["TopicId"], Is.EqualTo(new InheritBinding("faqs", "FaqTopicId")));
            Assert.That(result.ViewData.Model, Is.InstanceOf<InheritTopicWidgetConfig>());
            Assert.That(result.ViewData[FormFieldsTagHelper.InheritByDefaultViewDataKey], Is.EqualTo(true));
        });
    }

    [Test]
    public void GetForm_WithoutOptions_LeavesThemOut_StillCarriesBindings()
    {
        var result = (PartialViewResult)_handler.GetForm("Topic", "{\"faq@inherit\":{\"type\":\"faqs\"}}", null);

        Assert.Multiple(() =>
        {
            Assert.That(result.ViewData!.ContainsKey(FormFieldsTagHelper.InheritOptionsViewDataKey), Is.False);
            Assert.That(result.ViewData.ContainsKey(FormFieldsTagHelper.InheritBindingsViewDataKey), Is.True);
            Assert.That(result.ViewData.ContainsKey(FormFieldsTagHelper.InheritByDefaultViewDataKey), Is.False);
        });
    }

    [Test]
    public void GetForm_NoBindings_NoConfigType_OrNullOptions()
    {
        var plain = (PartialViewResult)_handler.GetForm("Plain", "{}", null, Options, false);
        var none = (PartialViewResult)_handler.GetForm("Topic", "{}", null, Options, false);

        Assert.Multiple(() =>
        {
            Assert.That(plain.ViewData!.ContainsKey(FormFieldsTagHelper.InheritBindingsViewDataKey), Is.False);
            Assert.That(none.ViewData!.ContainsKey(FormFieldsTagHelper.InheritBindingsViewDataKey), Is.False);
            Assert.That(() => _handler.GetForm("Topic", "{}", null, null!, false), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void GetProperties_MarksRelationFieldsInheritable()
    {
        var topic = new WidgetRegistrationInfo
        {
            Name = "Topic",
            Properties =
            [
                new FormPropertyInfo { Name = "TopicId", RelationKind = ContentRelationKind.Reference },
                new FormPropertyInfo { Name = "Heading" }
            ]
        };
        _widgets.GetByName("Topic").Returns(topic);

        var json = JsonSerializer.Serialize(((JsonResult)_handler.GetProperties("Topic")).Value);
        using var doc = JsonDocument.Parse(json);
        var props = doc.RootElement.GetProperty("properties").EnumerateArray()
            .ToDictionary(p => p.GetProperty("name").GetString()!, p => p.GetProperty("inheritable").GetBoolean());

        Assert.That(props, Is.EqualTo(new Dictionary<string, bool> { ["TopicId"] = true, ["Heading"] = false }));
    }

    [Test]
    public void Render_EmptyOptionsAndBindings_AreLeftOut()
    {
        var result = DynamicConfigurationForm.Render(new object(), inheritOptions: new Dictionary<string, IReadOnlyList<WidgetInheritOption>>(),
            inheritBindings: new Dictionary<string, InheritBinding>());

        Assert.Multiple(() =>
        {
            Assert.That(result.ViewData!.ContainsKey(FormFieldsTagHelper.InheritOptionsViewDataKey), Is.False);
            Assert.That(result.ViewData.ContainsKey(FormFieldsTagHelper.InheritBindingsViewDataKey), Is.False);
        });
    }

    [Test]
    public void RegistryHandler_DefaultInheritOverload_DelegatesToTheDisplayModeOverload()
    {
        IAdminRegistryHandler handler = new MinimalRegistryHandler();

        Assert.That(handler.GetForm("x", "{}", WidgetDisplayMode.List, Options, true), Is.InstanceOf<NotFoundResult>());
    }

    private sealed class MinimalRegistryHandler : IAdminRegistryHandler
    {
        public IActionResult GetAll() => new OkResult();
        public IActionResult GetProperties(string name) => new OkResult();
    }

    [Test]
    public async Task RelationBinder_ExemptField_SkipsRequiredOnly()
    {
        var relations = Substitute.For<IContentRelations>();
        relations.GetNodesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, RelationNode>());
        var binder = new RelationBinder(relations);
        var config = new InheritTopicWidgetConfig();

        var exempt = await binder.ValidateAsync(config, "Topic", ["TopicId"]);
        var required = await binder.ValidateAsync(config, "Topic");

        Assert.Multiple(() =>
        {
            Assert.That(exempt, Is.Null);
            Assert.That(required!.ErrorField, Is.EqualTo("TopicId"));
            Assert.That(() => binder.ValidateAsync(config, "Topic", null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void WidgetConfigurationJson_Validate_Exempt_PassesItOn_EmptyUsesThePlainCheck()
    {
        WidgetConfigurationJson.Validate(_widgets, "Topic", null, WidgetDisplayMode.Single, ["TopicId"]);
        WidgetConfigurationJson.Validate(_widgets, "Topic", "{\"a\":1}", WidgetDisplayMode.List, []);

        _widgets.Received().ValidateConfiguration("Topic", "{}", WidgetDisplayMode.Single,
            Arg.Is<IReadOnlyCollection<string>>(e => e.Contains("TopicId")));
        _widgets.Received().ValidateConfiguration("Topic", "{\"a\":1}", WidgetDisplayMode.List);
    }

    [Test]
    public void ExtractRelations_NoTypeAndNoJson_IsAnEmptyObject()
    {
        var (json, relations) = WidgetConfigurationJson.ExtractRelations((Type?)null, null);

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo("{}"));
            Assert.That(relations, Is.Empty);
        });
    }
}
