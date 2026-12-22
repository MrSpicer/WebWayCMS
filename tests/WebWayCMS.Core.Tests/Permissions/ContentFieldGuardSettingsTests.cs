using System.Security.Claims;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

/// <summary>Which changed settings of an item's component the field rules refuse.</summary>
[TestFixture]
public class ContentFieldGuardSettingsTests
{
    private const string Items = "contentzoneitems";
    private static readonly Guid Item = Guid.NewGuid();
    private IPermissionService _permissions = null!;
    private IContentAncestry _ancestry = null!;
    private IContentActorContext _actors = null!;
    private IContentWriteHandlerRegistry _handlers = null!;
    private FixtureComponentDescriber _describer = null!;
    private List<PermissionRequest> _asked = null!;

    [SetUp]
    public void SetUp()
    {
        _asked = [];
        _permissions = Substitute.For<IPermissionService>();
        _permissions.CheckManyAsync(Arg.Any<IReadOnlyList<PermissionRequest>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var requests = call.Arg<IReadOnlyList<PermissionRequest>>();
            _asked.AddRange(requests);
            return requests.Select(r => new PermissionDecision(r.Field != "secret", PermissionDecisionReason.Rule)).ToList();
        });
        _ancestry = Substitute.For<IContentAncestry>();
        _ancestry.DescribeAsync(Item, Arg.Any<ContentVariant>(), Arg.Any<CancellationToken>())
            .Returns(new ContentItemFacts("u9", ContentVersionState.Draft, [Guid.Empty]));
        _actors = Substitute.For<IContentActorContext>();
        _actors.Current.Returns(new ContentActor(Guid.NewGuid(),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Cookies")), false));
        var items = Substitute.For<IContentWriteHandler>();
        items.CreateEmptyUpsertViewModel().Returns(_ => new FixtureComponentForm());
        _handlers = Substitute.For<IContentWriteHandlerRegistry>();
        _handlers.GetHandler(Items).Returns(items);
        _handlers.GetHandler("faqs").Returns(items);
        _describer = new FixtureComponentDescriber();
    }

    private ContentFieldGuard Guard()
    {
        var services = new ServiceCollection().AddSingleton(_handlers).BuildServiceProvider();
        return new ContentFieldGuard(_permissions, _ancestry, _actors, services, new ContentVariantScope(), [_describer]);
    }

    private static FixtureComponentForm Form(string key, string settings) => new() { Key = key, Settings = settings };

    [Test]
    public async Task RefusalAsync_NamesTheChangedSettingsTheActorMayNotEdit_AskedOnTheComponent()
    {
        var refusal = await Guard().RefusalAsync(Items, Item,
            Form("Hero", "{\"heading\":\"a\",\"secret\":\"s\"}"), Form("hero", "{\"heading\":\"b\",\"secret\":\"t\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Is.EqualTo("You are not allowed to change Secret."));
            Assert.That(_asked.Select(r => r.Field), Is.EquivalentTo(new[] { "heading", "secret" }));
            Assert.That(_asked.All(r => r.Permission == ContentPermissions.Edit && r.ContentType == Items
                && r.ComponentKind == PermissionTargetKind.Widget && r.ComponentKey == "hero" && r.NodeId == Item));
        });
    }

    [Test]
    public async Task RefusalAsync_UnchangedSettings_AskNothing()
    {
        var refusal = await Guard().RefusalAsync(Items, Item, Form("Hero", "{\"secret\":\"s\"}"), Form("Hero", "{\"SECRET\":\"s\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(refusal, Is.Null);
            Assert.That(_asked, Is.Empty);
        });
    }

    [Test]
    public async Task RefusalAsync_ANewItemOrAnotherComponent_IsComparedWithTheDefaults()
    {
        var created = await Guard().RefusalAsync(Items, null, null, Form("Hero", "{\"secret\":\"s\"}"));
        var switched = await Guard().RefusalAsync(Items, Item, Form("Banner", "{\"secret\":\"s\"}"), Form("Hero", "{\"secret\":\"s\"}"));
        var defaults = await Guard().RefusalAsync(Items, Item, Form("Banner", "{\"secret\":\"s\"}"), Form("Hero", "{\"secret\":\"\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(created, Is.EqualTo("You are not allowed to change Secret."));
            Assert.That(switched, Is.EqualTo("You are not allowed to change Secret."));
            Assert.That(defaults, Is.Null);
        });
    }

    [Test]
    public async Task RefusalAsync_AsksNoSetting_WithoutAComponent()
    {
        var otherType = await Guard().RefusalAsync("faqs", Item, null, Form("Hero", "{\"secret\":\"s\"}"));
        var noKey = await Guard().RefusalAsync(Items, Item, null, Form("", "{\"secret\":\"s\"}"));
        var undescribed = await Guard().RefusalAsync(Items, Item, null, new object());
        _describer.SettingsType = null;
        var noSettings = await Guard().RefusalAsync(Items, Item, null, Form("Hero", "{\"secret\":\"s\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(new[] { otherType, noKey, undescribed, noSettings }, Is.All.Null);
            Assert.That(_asked, Is.Empty);
        });
    }
}
