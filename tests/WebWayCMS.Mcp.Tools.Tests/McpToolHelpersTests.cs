using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using ModelContextProtocol;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.ContentOperations;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Variants;

namespace WebWayCMS.Mcp.Tests;

[TestFixture]
public class McpToolHelpersTests
{
    private static JsonElement Json(string raw) => JsonSerializer.Deserialize<JsonElement>(raw);

    /// <summary>Produces a JSON <em>string</em> element whose text content is <paramref name="content"/>,
    /// mimicking clients that send the "fields" object encoded as a string.</summary>
    private static JsonElement JsonString(string content) => JsonSerializer.SerializeToElement(content);

    [Test]
    public void ResolveHandler_WhenRegistered_ReturnsHandler()
    {
        var registry = Substitute.For<IAdminHandlerRegistry>();
        var handler = Substitute.For<IAdminCrudHandler>();
        registry.GetHandler("pages").Returns(handler);

        Assert.That(McpToolHelpers.ResolveHandler(registry, "pages"), Is.SameAs(handler));
    }

    [Test]
    public void ResolveHandler_WhenMissing_Throws()
    {
        var registry = Substitute.For<IAdminHandlerRegistry>();
        registry.GetHandler(Arg.Any<string>()).Returns((IAdminCrudHandler?)null);

        Assert.That(() => McpToolHelpers.ResolveHandler(registry, "nope"),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public void Unwrap_ExtractsValueFromJsonAndObjectResults_AndNullOtherwise()
    {
        Assert.Multiple(() =>
        {
            Assert.That(McpToolHelpers.Unwrap(new JsonResult("a")), Is.EqualTo("a"));
            Assert.That(McpToolHelpers.Unwrap(new OkObjectResult("b")), Is.EqualTo("b"));
            Assert.That(McpToolHelpers.Unwrap(new NotFoundResult()), Is.Null);
        });
    }

    [Test]
    public void DeleteResult_WhenRefusedWithNullMessage_ThrowsTheFallbackReason()
    {
        Assert.That(() => McpToolHelpers.DeleteResult((false, (string?)null)),
            Throws.TypeOf<McpException>().With.Message.EqualTo("The version could not be deleted."));
    }

    [Test]
    public void Merge_OverlaysProvidedFields_AndPreservesOthers()
    {
        var baseModel = new FakeUpsertViewModel { Title = "orig", Body = "keep" };

        var merged = (FakeUpsertViewModel)McpToolHelpers.Merge(baseModel, Json("{\"title\":\"new\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(merged.Title, Is.EqualTo("new"));
            Assert.That(merged.Body, Is.EqualTo("keep"));
        });
    }

    [Test]
    public void Merge_WhenFieldsNotObject_Throws()
    {
        var baseModel = new FakeUpsertViewModel { Title = "orig" };

        Assert.That(() => McpToolHelpers.Merge(baseModel, Json("123")),
            Throws.TypeOf<McpException>().With.Message.EqualTo("fields must be a JSON object"));
    }

    [Test]
    public void Merge_WhenFieldIsUnknown_ThrowsNamingItWithAHint()
    {
        var baseModel = new FakeUpsertViewModel { Title = "orig" };

        Assert.That(() => McpToolHelpers.Merge(baseModel, Json("{\"tilte\":\"new\"}")),
            Throws.TypeOf<McpException>().With.Message.EqualTo(
                "Unknown field 'tilte' (did you mean 'title'?). describe_content_type lists the fields."));
    }

    [Test]
    public void Merge_WhenFieldsAreStringEncodedObject_OverlaysProvidedFields()
    {
        var baseModel = new FakeUpsertViewModel { Title = "orig", Body = "keep" };

        var merged = (FakeUpsertViewModel)McpToolHelpers.Merge(baseModel, JsonString("{\"title\":\"new\"}"));

        Assert.Multiple(() =>
        {
            Assert.That(merged.Title, Is.EqualTo("new"));
            Assert.That(merged.Body, Is.EqualTo("keep"));
        });
    }

    [Test]
    public void Merge_WhenFieldsAreBlankString_Throws()
    {
        var baseModel = new FakeUpsertViewModel { Title = "orig" };

        Assert.That(() => McpToolHelpers.Merge(baseModel, JsonString("   ")),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public void Merge_WhenFieldsAreInvalidJsonString_Throws()
    {
        var baseModel = new FakeUpsertViewModel { Title = "orig" };

        Assert.That(() => McpToolHelpers.Merge(baseModel, JsonString("{not json")),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public void Merge_WhenFieldHasNullValue_OverwritesWithNull()
    {
        var baseModel = new FakeUpsertViewModel { Id = Guid.NewGuid() };

        var merged = (FakeUpsertViewModel)McpToolHelpers.Merge(baseModel, Json("{\"id\":null}"));

        Assert.That(merged.Id, Is.Null);
    }

    [Test]
    public void Merge_WhenFieldsAreStringEncodedNonObject_Throws()
    {
        var baseModel = new FakeUpsertViewModel { Title = "orig" };

        Assert.That(() => McpToolHelpers.Merge(baseModel, JsonString("[1,2]")),
            Throws.TypeOf<McpException>());
    }

    [Test]
    public void DescribeFields_ReturnsNonHiddenFormProperties_OrderedByOrder()
    {
        var fields = McpToolHelpers.DescribeFields(new FakeUpsertViewModel());

        // Ignored (no FormProperty) and Id (hidden) are excluded; ordered by Order.
        Assert.That(fields.Select(f => f.Name), Is.EqualTo(new[] { "title", "body", "slug" }));

        var title = fields.Single(f => f.Name == "title");
        var body = fields.Single(f => f.Name == "body");
        var slug = fields.Single(f => f.Name == "slug");

        Assert.Multiple(() =>
        {
            Assert.That(title.Required, Is.True);                 // via FormProperty.IsRequired
            Assert.That(title.HelpText, Is.Null);                 // empty help text -> null
            Assert.That(body.Required, Is.False);
            Assert.That(body.HelpText, Is.EqualTo("The body"));
            Assert.That(body.EditorType, Is.EqualTo("RichText"));
            Assert.That(slug.Required, Is.True);                  // via [Required]
            Assert.That(slug.Label, Is.EqualTo("Slug"));          // empty label -> property name
        });
    }

    private static IContentVariantAxis SegmentAxis(params string[] values)
    {
        var axis = Substitute.For<IContentVariantAxis>();
        axis.Name.Returns("segment");
        axis.GetOptions().Returns(values.Select(v => new ContentVariantAxisOption { Value = v, Label = v }).ToList());
        return axis;
    }

    [Test]
    public void ToVariant_NormalizesCultureAndSegment()
    {
        var axes = new[] { SegmentAxis("seg") };
        Assert.Multiple(() =>
        {
            Assert.That(McpToolHelpers.ToVariant(null, null, axes: axes), Is.EqualTo(ContentVariant.Default));
            Assert.That(McpToolHelpers.ToVariant("  ", "", axes: axes), Is.EqualTo(ContentVariant.Default));
            Assert.That(McpToolHelpers.ToVariant(" FR-CA ", " seg ", axes: axes), Is.EqualTo(new ContentVariant("fr-ca", "seg")));
        });
    }

    [Test]
    public void ToVariant_InvalidCulture_Throws()
    {
        Assert.That(() => McpToolHelpers.ToVariant("not a tag!", null), Throws.TypeOf<McpException>());
    }

    [Test]
    public void ToVariant_UnknownOrOverlongSegment_Throws()
    {
        var axes = new[] { SegmentAxis(new string('x', 65)) };
        Assert.Multiple(() =>
        {
            Assert.That(() => McpToolHelpers.ToVariant(null, "unknown", axes: axes),
                Throws.TypeOf<McpException>().With.Message.Contains("not a known segment"));
            Assert.That(() => McpToolHelpers.ToVariant(null, new string('x', 65), axes: axes),
                Throws.TypeOf<McpException>().With.Message.Contains("too long"));
            Assert.That(() => McpToolHelpers.ToVariant(null, "anything"),
                Throws.TypeOf<McpException>().With.Message.Contains("not a known segment"));
        });
    }

    [Test]
    public void UseVariant_DefaultOrNoScope_ReturnsNull_ElseOpensTheScope()
    {
        var scope = new ContentVariantScope();
        var axes = new[] { SegmentAxis("seg") };

        Assert.Multiple(() =>
        {
            Assert.That(McpToolHelpers.UseVariant(null, "fr-ca", null), Is.Null);
            Assert.That(McpToolHelpers.UseVariant(scope, null, null), Is.Null);
        });

        using (McpToolHelpers.UseVariant(scope, "fr-ca", "seg", axes: axes))
        {
            Assert.That(scope.Current, Is.EqualTo(new ContentVariant("fr-ca", "seg")));
        }
    }

    [Test]
    public void ToVariant_WithASite_ValidatesTheEnabledCultures()
    {
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns(new List<SiteCultureInfo>
        {
            new("en-us", true, 0),
            new("fr-ca", false, 1),
        });

        Assert.Multiple(() =>
        {
            // The default culture's own tag is the bare default variant, not a separate language.
            Assert.That(McpToolHelpers.ToVariant("en-us", null, site), Is.EqualTo(ContentVariant.Default));
            Assert.That(McpToolHelpers.ToVariant("fr-ca", null, site), Is.EqualTo(new ContentVariant("fr-ca", string.Empty)));
            Assert.That(() => McpToolHelpers.ToVariant("de", null, site),
                Throws.TypeOf<McpException>().With.Message.Contains("not an enabled culture"));
        });
    }

    [Test]
    public async Task GetUpsertForVariantAsync_MissingVariant_StartsFromTheDefault()
    {
        var scope = new ContentVariantScope();
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.GetUpsertViewModelAsync(Arg.Any<Guid?>(), Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => scope.Current == ContentVariant.Default ? new FakeUpsertViewModel { Title = "default" } : null);

        using (scope.Use(new ContentVariant("fr-ca", string.Empty)))
        {
            var model = await McpToolHelpers.GetUpsertForVariantAsync(
                handler, Guid.NewGuid(), scope, new QueryCollection(), CancellationToken.None);

            Assert.That(model, Is.InstanceOf<FakeUpsertViewModel>());
        }
    }

    [Test]
    public async Task DeleteVariantAsync_SuccessAndRefusal()
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        var id = Guid.NewGuid();
        handler.DeleteVariantAsync(id, "fr-ca", string.Empty, Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(true));

        var deleted = await McpToolHelpers.DeleteVariantAsync(handler, id, new ContentVariant("fr-ca", string.Empty), CancellationToken.None);

        handler.DeleteVariantAsync(id, "fr-ca", string.Empty, Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "live"));

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Deleted, Is.True);
            Assert.That(async () => await McpToolHelpers.DeleteVariantAsync(
                    handler, id, new ContentVariant("fr-ca", string.Empty), CancellationToken.None),
                Throws.TypeOf<McpException>().With.Message.EqualTo("live"));
        });
    }

    [Test]
    public void ResolveVersioned_NeedsVersionHistory()
    {
        var registry = Substitute.For<IAdminHandlerRegistry>();
        var versioned = Substitute.For<IAdminCrudHandler>();
        versioned.SupportsVersionHistory.Returns(true);
        var plain = Substitute.For<IAdminCrudHandler>();
        registry.GetHandler("pages").Returns(versioned);
        registry.GetHandler("widgets").Returns(plain);

        Assert.Multiple(() =>
        {
            Assert.That(McpToolHelpers.ResolveVersioned(registry, "pages"), Is.SameAs(versioned));
            Assert.That(() => McpToolHelpers.ResolveVersioned(registry, "widgets"),
                Throws.TypeOf<McpException>().With.Message.EqualTo("Content type 'widgets' does not support version history."));
        });
    }

    [Test]
    public void EmptyQuery_HasNoValues()
        => Assert.That(McpToolHelpers.EmptyQuery, Is.Empty);

    [Test]
    public void RequirePermissionAsync_AllowsOnlyWhatTheRulesAllow()
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Is<PermissionRequest>(r => r.Permission == "logs.view"), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
        permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Is<PermissionRequest>(r => r.Permission == "users.manage"), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.NoRule));

        Assert.Multiple(() =>
        {
            Assert.That(() => McpToolHelpers.RequirePermissionAsync(TestCaller.Editor, permissions, "logs.view"), Throws.Nothing);
            Assert.That(() => McpToolHelpers.RequirePermissionAsync(TestCaller.Editor, permissions, "users.manage"),
                Throws.TypeOf<McpException>().With.Message.EqualTo("This action requires the 'users.manage' permission."));
            Assert.That(() => McpToolHelpers.RequirePermissionAsync(TestCaller.Admin, null, "logs.view"), Throws.TypeOf<McpException>());
            Assert.That(() => McpToolHelpers.RequirePermissionAsync(null!, permissions, "logs.view"), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void RequireOnItemAsync_AllowsOnlyWhatTheRulesAllowOnTheItem()
    {
        var allowed = Guid.NewGuid();
        var denied = Guid.NewGuid();
        var items = Substitute.For<IItemPermissions>();
        items.AllowsAsync(TestCaller.Editor.User, "content.restore", allowed, null, Arg.Any<CancellationToken>()).Returns(true);

        Assert.Multiple(() =>
        {
            Assert.That(() => McpToolHelpers.RequireOnItemAsync(TestCaller.Editor, items, "content.restore", allowed), Throws.Nothing);
            Assert.That(() => McpToolHelpers.RequireOnItemAsync(TestCaller.Editor, items, "content.restore", denied),
                Throws.TypeOf<McpException>().With.Message.EqualTo($"This action requires the 'content.restore' permission on '{denied}'."));
            Assert.That(() => McpToolHelpers.RequireOnItemAsync(TestCaller.Admin, null, "content.restore", allowed), Throws.TypeOf<McpException>());
            Assert.That(() => McpToolHelpers.RequireOnItemAsync(null!, items, "content.restore", allowed), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void RequireViewAsync_AnItemTheCallerMayNotView_IsNotFound()
    {
        var allowed = Guid.NewGuid();
        var denied = Guid.NewGuid();
        var items = Substitute.For<IItemPermissions>();
        items.AllowsAsync(TestCaller.Editor.User, ContentPermissions.View, allowed, null, Arg.Any<CancellationToken>()).Returns(true);

        Assert.Multiple(() =>
        {
            Assert.That(() => McpToolHelpers.RequireViewAsync(TestCaller.Editor, items, "pages", allowed), Throws.Nothing);
            Assert.That(() => McpToolHelpers.RequireViewAsync(TestCaller.Editor, items, "pages", denied),
                Throws.TypeOf<McpException>().With.Message.EqualTo($"No 'pages' item found with id '{denied}'."));
            Assert.That(() => McpToolHelpers.RequireViewAsync(TestCaller.Editor, null, "pages", denied), Throws.Nothing);
            Assert.That(() => McpToolHelpers.RequireViewAsync(null!, items, "pages", allowed), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task RequireVersionViewAsync_AVersionTheCallerMayNotView_IsNotFound_ElseItsItem()
    {
        var allowed = Guid.NewGuid();
        var denied = Guid.NewGuid();
        var node = Guid.NewGuid();
        var items = Substitute.For<IItemPermissions>();
        items.AllowsVersionAsync(TestCaller.Editor.User, ContentPermissions.View, allowed, Arg.Any<CancellationToken>()).Returns(true);
        items.NodeOfVersionAsync(allowed, Arg.Any<CancellationToken>()).Returns(node);

        Assert.That(await McpToolHelpers.RequireVersionViewAsync(TestCaller.Editor, items, allowed), Is.EqualTo(node));
        Assert.That(await McpToolHelpers.RequireVersionViewAsync(TestCaller.Editor, null, denied), Is.Null);
        Assert.That(() => McpToolHelpers.RequireVersionViewAsync(TestCaller.Editor, items, denied),
            Throws.TypeOf<McpException>().With.Message.EqualTo($"No version found with id '{denied}'."));
        Assert.That(() => McpToolHelpers.RequireVersionViewAsync(null!, items, allowed), Throws.ArgumentNullException);
    }

    [Test]
    public void RequireTypeViewAsync_NeedsViewOnTheType()
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Is<PermissionRequest>(r => r.ContentType == "cmsroutes"), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(true, PermissionDecisionReason.Rule));
        permissions.CheckAsync(Arg.Any<PermissionSubject>(), Arg.Is<PermissionRequest>(r => r.ContentType == "widgets"), Arg.Any<CancellationToken>())
            .Returns(new PermissionDecision(false, PermissionDecisionReason.Rule));

        Assert.Multiple(() =>
        {
            Assert.That(() => McpToolHelpers.RequireTypeViewAsync(TestCaller.Editor, permissions, "cmsroutes"), Throws.Nothing);
            Assert.That(() => McpToolHelpers.RequireTypeViewAsync(TestCaller.Editor, permissions, "widgets"),
                Throws.TypeOf<McpException>().With.Message.EqualTo("This action requires the 'content.view' permission on 'widgets'."));
            Assert.That(() => McpToolHelpers.RequireTypeViewAsync(TestCaller.Editor, null, "widgets"), Throws.Nothing);
            Assert.That(() => McpToolHelpers.RequireTypeViewAsync(null!, permissions, "widgets"), Throws.ArgumentNullException);
        });
    }

    /// <summary>A form with a value field, a reference field and a field that can't be set.</summary>
    private sealed class SecretForm
    {
        public int Count { get; set; } = 3;

        public string? Secret { get; set; } = "s";

        public string Fixed => "f";
    }

    [Test]
    public async Task HideFieldsAsync_EmptiesTheFieldsTheCallerMayNotView()
    {
        var node = Guid.NewGuid();
        var fields = Substitute.For<IContentFieldAccess>();
        fields.ForFormAsync("pages", node, typeof(SecretForm), Arg.Any<CancellationToken>())
            .Returns(new ContentFormFieldAccess(["Count", "Secret", "Fixed"], []));

        var hidden = (SecretForm)await McpToolHelpers.HideFieldsAsync(fields, "pages", node, new SecretForm());
        var open = (SecretForm)await McpToolHelpers.HideFieldsAsync(null, "pages", node, new SecretForm());

        Assert.Multiple(() =>
        {
            Assert.That((hidden.Count, hidden.Secret, hidden.Fixed), Is.EqualTo((0, (string?)null, "f")));
            Assert.That((open.Count, open.Secret), Is.EqualTo((3, "s")));
            Assert.That(() => McpToolHelpers.HideFieldsAsync(fields, "pages", node, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public async Task HideFieldsAsync_AlsoLeavesOutTheHiddenSettingsOfTheItemsComponent()
    {
        var node = Guid.NewGuid();
        var fields = Substitute.For<IContentFieldAccess>();
        fields.ForFormAsync("pages", node, typeof(SecretForm), Arg.Any<CancellationToken>()).Returns(ContentFormFieldAccess.Open);
        var form = new SecretForm();

        await McpToolHelpers.HideFieldsAsync(fields, "pages", node, form);

        await fields.Received(1).HideSettingsAsync("pages", node, form, Arg.Any<CancellationToken>());
    }

    [Test]
    public void RequireAsync_WithoutAGate_RefusesEveryone()
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns("ct");

        Assert.That(() => McpToolHelpers.RequireAsync(handler, Data.Services.Lifecycle.ContentLifecycleAction.Save, null, TestCaller.Admin, null),
            Throws.TypeOf<McpException>().With.Message.EqualTo("You do not have permission to change 'ct' content."));
    }

    [TestCase(Data.Services.Lifecycle.ContentLifecycleAction.Submit, "You do not have permission to submit 'ct' content.")]
    [TestCase(Data.Services.Lifecycle.ContentLifecycleAction.Approve, "You do not have permission to approve 'ct' content.")]
    [TestCase(Data.Services.Lifecycle.ContentLifecycleAction.Reject, "You do not have permission to reject 'ct' content.")]
    [TestCase(Data.Services.Lifecycle.ContentLifecycleAction.Unpublish, "You do not have permission to publish 'ct' content.")]
    public void RequireAsync_Denied_NamesTheAction(Data.Services.Lifecycle.ContentLifecycleAction action, string message)
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns("ct");
        var lifecycle = Substitute.For<Data.Services.Lifecycle.IContentLifecycle>();
        lifecycle.AuthorizeAsync(Arg.Any<Data.Services.Lifecycle.ContentOperation>(), Arg.Any<CancellationToken>())
            .Returns(Data.Services.Lifecycle.ContentGuardDecision.Deny("No."));

        Assert.That(() => McpToolHelpers.RequireAsync(handler, action, Guid.NewGuid(), TestCaller.Admin, lifecycle),
            Throws.TypeOf<McpException>().With.Message.EqualTo(message));
    }

    [Test]
    public void RequireAsync_ADraftAwaitingApproval_IsToldSo()
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns("ct");
        var lifecycle = Substitute.For<Data.Services.Lifecycle.IContentLifecycle>();
        lifecycle.AuthorizeAsync(Arg.Any<Data.Services.Lifecycle.ContentOperation>(), Arg.Any<CancellationToken>())
            .Returns(Data.Services.Lifecycle.ContentGuardDecision.Deny(Services.Permissions.PermissionLifecycleGuard.ApprovalRequiredMessage));

        Assert.That(() => McpToolHelpers.RequireAsync(handler, Data.Services.Lifecycle.ContentLifecycleAction.Publish, Guid.NewGuid(), TestCaller.Admin, lifecycle),
            Throws.TypeOf<McpException>().With.Message.EqualTo(Services.Permissions.PermissionLifecycleGuard.ApprovalRequiredMessage));
    }

    [Test]
    public void RequireAsync_AnItemInTheRecycleBin_IsToldSo()
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns("ct");
        var lifecycle = Substitute.For<Data.Services.Lifecycle.IContentLifecycle>();
        lifecycle.AuthorizeAsync(Arg.Any<Data.Services.Lifecycle.ContentOperation>(), Arg.Any<CancellationToken>())
            .Returns(Data.Services.Lifecycle.ContentGuardDecision.Deny(Data.Services.RecycleBin.RecycleBinLifecycleGuard.InBinMessage));

        Assert.That(() => McpToolHelpers.RequireAsync(handler, Data.Services.Lifecycle.ContentLifecycleAction.Publish, Guid.NewGuid(), TestCaller.Admin, lifecycle),
            Throws.TypeOf<McpException>().With.Message.EqualTo(Data.Services.RecycleBin.RecycleBinLifecycleGuard.InBinMessage));
    }

    [Test]
    public void DeleteResult_OnlyTheOrdinaryRefusalIsAResult()
    {
        Assert.Multiple(() =>
        {
            Assert.That(McpToolHelpers.DeleteResult((true, null)).Deleted, Is.True);
            Assert.That(McpToolHelpers.DeleteResult((false, IAdminCrudHandler.VersionNotDeletedMessage)).Deleted, Is.False);
            Assert.That(() => McpToolHelpers.DeleteResult((false, "in history")), Throws.TypeOf<McpException>().With.Message.EqualTo("in history"));
        });
    }

    [Test]
    public void DescribeFields_DescribesTheRelations()
    {
        var fields = McpToolHelpers.DescribeFields(new RelatedUpsertViewModel());

        Assert.That(fields.Where(f => f.Relation != null), Is.Not.Empty.And.All.Matches<McpFieldInfo>(f => f.EditorType.Length > 0));
    }

    [Test]
    public void Answer_GivesTheValue_AlsoOfAWriteTheHandlerRefused_AndThrowsAnyOtherError()
    {
        var refused = new AdminSaveResult(false, "no");
        var error = new ContentOperationError(ContentFailureKind.Refused, "no");

        Assert.Multiple(() =>
        {
            Assert.That(McpToolHelpers.Answer(new ContentOperationResult<string> { Value = "v" }), Is.EqualTo("v"));
            Assert.That(McpToolHelpers.Answer(new ContentOperationResult<AdminSaveResult> { Value = refused, Error = error }), Is.SameAs(refused));
            Assert.That(() => McpToolHelpers.Answer(new ContentOperationResult<string> { Error = error }),
                Throws.TypeOf<McpException>().With.Message.EqualTo("no"));
            Assert.That(() => McpToolHelpers.Answer<string>(null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Require_ThrowsTheCauseOfAValueThatCouldNotBeRead()
    {
        var error = new ContentOperationError(ContentFailureKind.Invalid, "bad") { Cause = new JsonException("path") };

        Assert.Multiple(() =>
        {
            Assert.That(() => McpToolHelpers.Require(error), Throws.TypeOf<JsonException>().With.Message.EqualTo("path"));
            Assert.That(() => McpToolHelpers.Require(null), Throws.Nothing);
        });
    }

    [Test]
    public void ToFields_CarriesTheRelation()
    {
        var fields = McpToolHelpers.ToFields(
        [
            new ContentFieldInfo("a", "A", "Text", true, "help", 1),
            new ContentFieldInfo("b", "B", "Guid", false, null, 2, new ContentRelationInfo("reference", "faqs", true, false)),
        ]);

        Assert.That(fields, Is.EqualTo(new[]
        {
            new McpFieldInfo("a", "A", "Text", true, "help", 1),
            new McpFieldInfo("b", "B", "Guid", false, null, 2, new McpRelationDescription("reference", "faqs", true, false)),
        }));
    }
}
