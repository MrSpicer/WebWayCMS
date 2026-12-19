using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Controllers.Api;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Forms;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Services;
using WebWayCMS.Services.Relations;
using WebWayCMS.Services.WidgetInheritance;

namespace WebWayCMS.Core.Tests.Inheritance;

/// <summary>The admin endpoints' inherit plumbing: the config form's ancestry query and the zone editor's save.</summary>
[TestFixture]
public class InheritAdminControllerTests
{
    private IAdminRegistryHandler _registryHandler = null!;
    private HandlerRegistryStub _handlers = null!;
    private IWidgetInheritOptionsProvider _options = null!;

    [SetUp]
    public void SetUp()
    {
        _registryHandler = Substitute.For<IAdminRegistryHandler>();
        var widgets = Substitute.For<IAdminCrudHandler>();
        widgets.ContentType.Returns("widgets");
        widgets.RegistryHandler.Returns(_registryHandler);
        _handlers = new HandlerRegistryStub([widgets]);
        _options = Substitute.For<IWidgetInheritOptionsProvider>();
        _options.GetOptionsAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, IReadOnlyList<WidgetInheritOption>>());
    }

    private AdminContentController Controller(bool withOptions = true)
        => new(_handlers, RegistrySubstitutes.Widgets(), new ContentRelationRegistry(_handlers), null, withOptions ? _options : null);

    [Test]
    public async Task RegistryForm_ItemOrZone_PassesTheAncestryOptions()
    {
        var item = Guid.NewGuid();
        var zone = Guid.NewGuid();

        await Controller().RegistryForm("widgets", "Topic", "{}", "single", itemId: item);
        await Controller().RegistryForm("widgets", "Topic", "{}", null, zoneId: zone);

        await _options.Received().GetOptionsAsync("Topic", item, null, Arg.Any<CancellationToken>());
        await _options.Received().GetOptionsAsync("Topic", null, zone, Arg.Any<CancellationToken>());
        // Editing an item keeps what is stored; adding into a zone starts fields in inherit mode.
        await _registryHandler.Received().GetFormAsync("Topic", "{}", WidgetDisplayMode.Single,
            Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>>(), false, Arg.Any<CancellationToken>());
        await _registryHandler.Received().GetFormAsync("Topic", "{}", null,
            Arg.Any<IReadOnlyDictionary<string, IReadOnlyList<WidgetInheritOption>>>(), true, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RegistryForm_NoPlacement_OrNoProvider_RendersThePlainForm()
    {
        await Controller().RegistryForm("widgets", "Topic", "{}", "list", itemId: Guid.Empty, zoneId: Guid.Empty);
        await Controller(withOptions: false).RegistryForm("widgets", "Topic", "{}", "list", itemId: Guid.NewGuid());

        await _options.DidNotReceive().GetOptionsAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        await _registryHandler.Received(2).GetFormAsync("Topic", "{}", WidgetDisplayMode.List, null, false, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RegistryForm_UnknownType_IsNotFound()
    {
        Assert.That(await Controller().RegistryForm("nope", "Topic", "{}"), Is.InstanceOf<NotFoundObjectResult>());
    }

    private (ContentZoneApiController Controller, IContentZoneService Service, IRelationBinder Binder) Api()
    {
        var service = Substitute.For<IContentZoneService>();
        var widgets = InheritanceTestSupport.Widgets();
        widgets.ValidateConfiguration(Arg.Any<string>(), Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>(), Arg.Any<IReadOnlyCollection<string>>()).Returns(new List<string>());
        widgets.ValidateConfiguration(Arg.Any<string>(), Arg.Any<object>(), Arg.Any<WidgetDisplayMode?>()).Returns(new List<string>());
        var binder = Substitute.For<IRelationBinder>();
        binder.ValidateAsync(Arg.Any<object>(), Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns((AdminSaveResult?)null);
        var routes = Substitute.For<IRouteRegistrationService>();
        var controller = new ContentZoneApiController(service, Substitute.For<IContentZoneModel>(), routes, widgets, binder,
            InheritanceTestSupport.ContentTypes(), InheritanceTestSupport.Relations());
        new MvcHarness().Configure(controller, ["Admin"]);
        service.GetParentPageNodeForZoneAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        service.AddItemAsync(Arg.Any<Guid>(), Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<ContentZoneItemDTO>() with { Version = new ContentVersion { Node = new ContentNode { Id = Guid.NewGuid() } } });
        return (controller, service, binder);
    }

    [Test]
    public async Task SaveItem_BadBinding_IsABadRequest()
    {
        var (controller, service, _) = Api();

        var result = await controller.SaveItem(new SaveItemRequest
        {
            ZoneId = Guid.NewGuid(), ComponentName = "Topic",
            ComponentPropertiesJson = "{\"TopicId@inherit\":{\"type\":\"faqs\",\"relation\":\"Nope\"}}"
        }, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<BadRequestObjectResult>());
        await service.DidNotReceive().AddItemAsync(Arg.Any<Guid>(), Arg.Any<ContentZoneItemDTO>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SaveItem_ValidBinding_IsStored_WithTheRequiredExemption()
    {
        var (controller, service, binder) = Api();

        var result = await controller.SaveItem(new SaveItemRequest
        {
            ZoneId = Guid.NewGuid(), ComponentName = "Topic",
            ComponentPropertiesJson = "{\"TopicId@inherit\":{\"type\":\"faqs\",\"relation\":\"FaqTopicId\"}}"
        }, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        await service.Received().AddItemAsync(Arg.Any<Guid>(),
            Arg.Is<ContentZoneItemDTO>(i => i.ComponentPropertiesJson.Contains("TopicId@inherit")), Arg.Any<CancellationToken>());
        await binder.Received().ValidateAsync(Arg.Any<object>(), Arg.Any<string>(),
            Arg.Is<IReadOnlyCollection<string>>(e => e.Contains("TopicId")), Arg.Any<CancellationToken>());
    }
}
