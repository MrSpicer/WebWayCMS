using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.Core.Tests.ContentOperations;

[TestFixture]
public class ContentOperationServiceTests
{
    private static readonly ContentOperationCaller Caller = OperationSetup.Caller;
    private static readonly ContentOperationCaller French = Caller with { Culture = "fr" };
    private OperationSetup _setup = null!;
    private Guid _id;

    [SetUp]
    public void SetUp()
    {
        _setup = new OperationSetup();
        _id = _setup.Node;
    }

    private static JsonElement Json(string raw) => OperationSetup.Json(raw);

    private void Stored(object? form)
        => _setup.Articles.GetUpsertViewModelAsync(_id, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>()).Returns(form);

    private static ContentFailureKind? KindOf<T>(ContentOperationResult<T> result) => result.Error?.Kind;

    [Test]
    public void Constructor_WithoutARegistry_Throws()
        => Assert.That(() => new ContentOperationService(null!), Throws.ArgumentNullException);

    [Test]
    public async Task EveryOperation_OnAnUnknownType_IsNotFound()
    {
        var s = _setup.Service;
        var parent = new ContentParent("nope", _id);
        ContentOperationError?[] errors =
        [
            (await s.DescribeTypeAsync(Caller, "nope")).Error,
            (await s.ListRegistryAsync(Caller, "nope")).Error,
            (await s.GetRegistryEntryAsync(Caller, "nope", "x")).Error,
            (await s.ListAsync(Caller, "nope", 0, 10)).Error,
            (await s.ListSecondaryAsync(Caller, "nope", "x", 0, 10)).Error,
            (await s.GetAsync(Caller, "nope", _id)).Error,
            (await s.CreateAsync(Caller, "nope", Json("{}"))).Error,
            (await s.UpdateAsync(Caller, "nope", _id, Json("{}"))).Error,
            (await s.DeleteAsync(Caller, "nope", _id)).Error,
            (await s.PublishAsync(Caller, "nope", _id)).Error,
            (await s.GetStateAsync(Caller, "nope", _id)).Error,
            (await s.CreateVariantAsync(French, "nope", _id)).Error,
            (await s.ListChildrenAsync(Caller, parent, "articles")).Error,
            (await s.ListChildrenAsync(Caller, new ContentParent("lists", _id), "nope")).Error,
            (await s.ListVersionsAsync(Caller, "nope", _id)).Error,
        ];

        Assert.Multiple(() =>
        {
            Assert.That(errors.Select(e => e?.Kind), Is.All.EqualTo(ContentFailureKind.NotFound));
            Assert.That(errors[0]!.Message, Is.EqualTo("No content type 'nope' is registered."));
        });
        Assert.That(await s.GetVersionNumberAsync(Caller, "nope", _id), Is.Null);
    }

    [Test]
    public async Task EveryWrite_TheGateRefuses_IsForbidden_AndNothingIsWritten()
    {
        _setup.Decision = ContentGuardDecision.Deny("no");
        var s = _setup.Service;
        var list = new ContentParent("lists", _id);
        ContentOperationError?[] errors =
        [
            (await s.CreateAsync(Caller, "articles", Json("{}"))).Error,
            (await s.UpdateAsync(Caller, "articles", _id, Json("{}"))).Error,
            (await s.DeleteAsync(Caller, "articles", _id)).Error,
            (await s.PublishAsync(Caller, "articles", _id)).Error,
            (await s.UnpublishAsync(Caller, "articles", _id)).Error,
            (await s.ReviewAsync(Caller, "articles", _id, "submit", null)).Error,
            (await s.CreateVariantAsync(French, "articles", _id)).Error,
            (await s.DeleteVariantAsync(French, "articles", _id)).Error,
            (await s.ReorderChildrenAsync(Caller, list, "articles", [])).Error,
            (await s.MoveAsync(Caller, list, "articles", _id)).Error,
            (await s.RestoreVersionAsync(Caller, "articles", _id)).Error,
            (await s.DeleteVersionAsync(Caller, "articles", _id)).Error,
        ];

        Assert.That(errors.Select(e => e?.Kind), Is.All.EqualTo(ContentFailureKind.Forbidden));
        await _setup.Articles.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _setup.Articles.DidNotReceive().TryDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        Assert.That(_setup.Asked.Select(o => o.Action), Is.EqualTo(new[]
        {
            ContentLifecycleAction.Save, ContentLifecycleAction.Save, ContentLifecycleAction.Delete, ContentLifecycleAction.Publish,
            ContentLifecycleAction.Unpublish, ContentLifecycleAction.Submit, ContentLifecycleAction.CreateVariant,
            ContentLifecycleAction.DeleteVariant, ContentLifecycleAction.Reorder, ContentLifecycleAction.Move,
            ContentLifecycleAction.Restore, ContentLifecycleAction.DeleteVersion,
        }));
    }

    [Test]
    public async Task EveryItemRead_TheCallerMayNotView_IsNotFound()
    {
        _setup.MayView = false;
        var s = _setup.Service;

        Assert.That(new[]
        {
            KindOf(await s.GetAsync(Caller, "articles", _id)),
            KindOf(await s.GetStateAsync(Caller, "articles", _id)),
            KindOf(await s.ListVersionsAsync(Caller, "articles", _id)),
            KindOf(await s.GetVersionAsync(Caller, "articles", _id)),
        }, Is.All.EqualTo(ContentFailureKind.NotFound));
    }

    [Test]
    public async Task EveryOperation_OpensTheCallersVariant_TheDefaultOneIncluded()
    {
        await _setup.Service.ListAsync(Caller, "articles", 0, 10);
        await _setup.Service.PublishAsync(French, "articles", _id);
        await _setup.Service.CreateVariantAsync(French, "articles", _id);
        var invalid = await _setup.Service.DeleteVariantAsync(Caller with { Culture = "not a tag" }, "articles", _id);
        var invalidRead = await _setup.Service.ListAsync(Caller with { Culture = "not a tag" }, "articles", 0, 10);

        Assert.Multiple(() =>
        {
            Assert.That(_setup.Variants, Is.EqualTo(new[] { ContentVariant.Default, new ContentVariant("fr", ""), ContentVariant.Default }));
            Assert.That(_setup.Asked[^1].Variant.Culture, Is.EqualTo("fr"));
            Assert.That((KindOf(invalid), KindOf(invalidRead)), Is.EqualTo(((ContentFailureKind?)ContentFailureKind.Invalid, (ContentFailureKind?)ContentFailureKind.Invalid)));
        });
        _setup.Filters.Received(1).Use();
    }

    // ─── types ──────────────────────────────────────────────────────────────

    [Test]
    public void ListTypes_ListsHandlersThenStoreOnlyTypes_WithTheirRegisteredNames()
    {
        _setup.ContentTypes = Substitute.For<IContentTypeRegistry>();
        _setup.ContentTypes.All.Returns([new ContentTypeDescriptor("articles", typeof(PageDTO)), new ContentTypeDescriptor("plain", typeof(PageDTO))]);
        _setup.Registrations = Substitute.For<IContentTypeRegistrationService>();
        _setup.Registrations.GetPublishedByKey().Returns(new Dictionary<string, ContentTypeRegistrationDTO>
        {
            ["articles"] = new() { DisplayName = "Article", PluralDisplayName = "Articles", Description = "d", Category = "c" },
        });

        var types = _setup.Service.ListTypes();

        Assert.Multiple(() =>
        {
            Assert.That(types.Select(t => t.ContentType), Is.EqualTo(new[] { "articles", "lists", "notes", "surface", "plain" }));
            Assert.That((types[0].DisplayName, types[0].PluralDisplayName, types[0].Description, types[0].Category), Is.EqualTo(("Article", "Articles", "d", "c")));
            Assert.That(types[1].ChildTypes, Is.EqualTo(new[] { "articles", "notes" }));
            Assert.That(types[3].IsContentType, Is.False);
            Assert.That((types[4].HasAdminHandler, types[4].SupportsPublishing), Is.EqualTo((false, false)));
            Assert.That(_setup.Bare.ListTypes().Select(t => t.ChildTypes), Is.All.Empty);
        });
    }

    [Test]
    public async Task DescribeTypeAsync_ListsTheFields_ForWhoMayUseTheType()
    {
        var described = await _setup.Service.DescribeTypeAsync(Caller, "articles");
        _setup.Granted = _ => false;
        var refused = await _setup.Service.DescribeTypeAsync(Caller, "articles");

        Assert.Multiple(() =>
        {
            Assert.That((described.Value!.ContentType, described.Value.DisplayName, described.Value.Fields.Count), Is.EqualTo(("articles", "ARTICLES", 5)));
            Assert.That(KindOf(refused), Is.EqualTo(ContentFailureKind.Forbidden));
        });
    }

    [Test]
    public async Task Registry_ListsOnlyTheEntriesTheCallerKnows()
    {
        var registry = Substitute.For<IAdminRegistryHandler>();
        registry.ItemContentType.Returns("articles");
        registry.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new JsonResult(new object[] { new { name = "A" }, new { name = "B" } }));
        registry.GetPropertiesAsync("A", Arg.Any<CancellationToken>()).Returns(new JsonResult("props"));
        registry.GetPropertiesAsync("gone", Arg.Any<CancellationToken>()).Returns(new NotFoundObjectResult(new { error = "x" }));
        _setup.Lists.RegistryHandler.Returns(registry);
        _setup.Fields.KnownComponentsAsync("articles", Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(new HashSet<string> { "A", "gone" });

        var listed = await _setup.Service.ListRegistryAsync(Caller, "lists");
        var bare = await _setup.Bare.ListRegistryAsync(Caller, "lists");
        var known = await _setup.Service.GetRegistryEntryAsync(Caller, "lists", "A");
        var hidden = await _setup.Service.GetRegistryEntryAsync(Caller, "lists", "B");
        var gone = await _setup.Service.GetRegistryEntryAsync(Caller, "lists", "gone");

        Assert.Multiple(() =>
        {
            Assert.That((List<object>)listed.Value!, Has.Count.EqualTo(1));
            Assert.That((object[])bare.Value!, Has.Length.EqualTo(2));
            Assert.That(known.Value, Is.EqualTo("props"));
            Assert.That(known.Success, Is.True);
            Assert.That(KindOf(hidden), Is.EqualTo(ContentFailureKind.Forbidden));
            Assert.That(KindOf(gone), Is.EqualTo(ContentFailureKind.NotFound));
        });
    }

    [Test]
    public async Task Registry_OfATypeWithoutItems_NeedsViewOnTheType()
    {
        var registry = Substitute.For<IAdminRegistryHandler>();
        registry.ItemContentType.Returns((string?)null);
        registry.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new JsonResult("all"));
        registry.GetPropertiesAsync("x", Arg.Any<CancellationToken>()).Returns(new NotFoundResult());
        _setup.Surface.RegistryHandler.Returns(registry);

        var all = await _setup.Service.ListRegistryAsync(Caller, "surface");
        var entry = await _setup.Service.GetRegistryEntryAsync(Caller, "surface", "x");
        _setup.Granted = _ => false;
        var refused = await _setup.Service.ListRegistryAsync(Caller, "surface");
        var none = await _setup.Service.GetRegistryEntryAsync(Caller, "articles", "x");

        Assert.Multiple(() =>
        {
            Assert.That(all.Value, Is.EqualTo("all"));
            Assert.That(KindOf(entry), Is.EqualTo(ContentFailureKind.NotFound));
            Assert.That(KindOf(refused), Is.EqualTo(ContentFailureKind.Forbidden));
            Assert.That(KindOf(none), Is.EqualTo(ContentFailureKind.NotSupported));
        });
    }

    // ─── items ──────────────────────────────────────────────────────────────

    [Test]
    public async Task ListAsync_PagesTheType_AndNeedsViewOnATypeThatIsNotContent()
    {
        _setup.Articles.GetApiListPageAsync(5, 10, Arg.Any<CancellationToken>()).Returns(new ContentPage<object>(["a"], 9, 5, 10));
        var page = await _setup.Service.ListAsync(Caller, "articles", 5, 10);
        _setup.Granted = _ => false;
        var refused = await _setup.Service.ListAsync(Caller, "surface", 0, 10);

        Assert.Multiple(() =>
        {
            Assert.That(page.Value!.Total, Is.EqualTo(9));
            Assert.That(KindOf(refused), Is.EqualTo(ContentFailureKind.Forbidden));
        });
    }

    [Test]
    public async Task ListSecondaryAsync_KnowsTheTypesKeys()
    {
        _setup.Articles.SecondaryApiListKeys.Returns(["topics"]);
        _setup.Articles.GetSecondaryApiListAsync("topics", Arg.Any<CancellationToken>()).Returns(["a", "b", "c"]);

        var page = await _setup.Service.ListSecondaryAsync(Caller, "articles", "topics", 1, 1);
        var unknown = await _setup.Service.ListSecondaryAsync(Caller, "articles", "other", 0, 1);
        var none = await _setup.Service.ListSecondaryAsync(Caller, "lists", "topics", 0, 1);

        Assert.Multiple(() =>
        {
            Assert.That(page.Value!.Items, Is.EqualTo(new[] { "b" }));
            Assert.That(unknown.Error!.Message, Does.Contain("Valid keys: topics."));
            Assert.That(KindOf(unknown), Is.EqualTo(ContentFailureKind.NotFound));
            Assert.That(KindOf(none), Is.EqualTo(ContentFailureKind.NotSupported));
        });
    }

    [Test]
    public async Task ListSecondaryAsync_OfATypeThatIsNotContent_NeedsViewOnTheType()
    {
        _setup.Surface.SecondaryApiListKeys.Returns(["topics"]);
        _setup.Surface.GetSecondaryApiListAsync("topics", Arg.Any<CancellationToken>()).Returns(["a"]);

        var allowed = await _setup.Service.ListSecondaryAsync(Caller, "surface", "topics", 0, 10);
        _setup.Granted = _ => false;
        var refused = await _setup.Service.ListSecondaryAsync(Caller, "surface", "topics", 0, 10);
        var unknownKey = await _setup.Service.ListSecondaryAsync(Caller, "surface", "other", 0, 10);

        Assert.Multiple(() =>
        {
            Assert.That(allowed.Value!.Items, Is.EqualTo(new[] { "a" }));
            Assert.That(KindOf(refused), Is.EqualTo(ContentFailureKind.Forbidden));
            Assert.That(KindOf(unknownKey), Is.EqualTo(ContentFailureKind.Forbidden), "the keys are not told either");
        });
        await _setup.Surface.Received(1).GetSecondaryApiListAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetAsync_GivesTheForm_ItsVersionAndTheHiddenFields()
    {
        _setup.Hidden = [nameof(OperationForm.Body), nameof(OperationForm.ExpectedVersionNumber)];
        Stored(new OperationForm { Title = "t", Body = "secret", ExpectedVersionNumber = 4 });

        var item = await _setup.Service.GetAsync(Caller, "articles", _id);
        var missing = await _setup.Service.GetAsync(Caller, "articles", Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(((OperationForm)item.Value!).Body, Is.Null);
            Assert.That(item.VersionNumber, Is.EqualTo(4));
            Assert.That(item.HiddenFields, Is.EqualTo(new[] { "body", "expectedVersionNumber" }));
            Assert.That(missing.Error, Is.EqualTo(new ContentOperationError(ContentFailureKind.NotFound, $"No 'articles' item found with id '{missing.Error!.Message.Split('\'')[3]}'.")));
        });
    }

    [Test]
    public async Task GetAsync_OfATypeThatIsNotContent_NeedsViewOnTheType_AndHidesNothing()
    {
        _setup.Hidden = [nameof(FakeUpsert.Name)];
        _setup.Surface.GetUpsertViewModelAsync(_id, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>()).Returns(new FakeUpsert { Name = "n" });

        var item = await _setup.Service.GetAsync(Caller, "surface", _id);
        _setup.Granted = _ => false;
        var refused = await _setup.Service.GetAsync(Caller, "surface", _id);

        Assert.Multiple(() =>
        {
            Assert.That(((FakeUpsert)item.Value!).Name, Is.EqualTo("n"));
            Assert.That(item.VersionNumber, Is.Null);
            Assert.That(KindOf(refused), Is.EqualTo(ContentFailureKind.Forbidden));
        });
    }

    [Test]
    public async Task GetVersionNumberAsync_ReadsTheFormsVersion()
    {
        Stored(new OperationForm { ExpectedVersionNumber = 7 });

        Assert.That((await _setup.Service.GetVersionNumberAsync(Caller, "articles", _id), await _setup.Service.GetVersionNumberAsync(Caller, "articles", Guid.NewGuid())),
            Is.EqualTo(((int?)7, (int?)null)));
    }

    [Test]
    public async Task CreateAsync_AsksWithTheItemsTarget_ThenSaves()
    {
        var zone = Guid.NewGuid();
        _setup.Articles.CreateTargetOf(Arg.Any<object>()).Returns((zone, "Widget"));

        var result = await _setup.Service.CreateAsync(Caller, "articles", Json("""{"title":"t"}"""));

        Assert.Multiple(() =>
        {
            Assert.That(result.Value!.Success, Is.True);
            Assert.That(_setup.Asked, Is.EqualTo(new[] { new ContentOperation(ContentLifecycleAction.Save, "articles", ComponentKey: "Widget", ParentNodeId: zone) }));
        });
        await _setup.Articles.Received(1).SaveUpsertAsync(Arg.Is<object>(o => ((OperationForm)o).Title == "t"), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CreateAsync_BadFields_AreInvalid_ButARefusalComesFirst()
    {
        var unknown = await _setup.Service.CreateAsync(Caller, "articles", Json("""{"nope":1}"""));
        var mistyped = await _setup.Service.CreateAsync(Caller, "articles", Json("""{"rank":"x"}"""));
        _setup.Decision = ContentGuardDecision.Deny("no");
        var refused = await _setup.Service.CreateAsync(Caller, "articles", Json("""{"nope":1}"""));

        Assert.Multiple(() =>
        {
            Assert.That(KindOf(unknown), Is.EqualTo(ContentFailureKind.Invalid));
            Assert.That(unknown.Error!.Message, Does.Contain("nope"));
            Assert.That(KindOf(mistyped), Is.EqualTo(ContentFailureKind.Invalid));
            Assert.That(mistyped.Error!.Cause, Is.InstanceOf<JsonException>());
            Assert.That(KindOf(refused), Is.EqualTo(ContentFailureKind.Forbidden));
        });
        await _setup.Articles.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CreateAsync_TheHandlerRefuses_CarriesItsAnswerAndTheError()
    {
        _setup.Articles.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(new AdminSaveResult(false, "Title is required.", "Title"), new AdminSaveResult(false));

        var invalid = await _setup.Service.CreateAsync(Caller, "articles", Json("{}"));
        var silent = await _setup.Service.CreateAsync(Caller, "articles", Json("{}"));

        Assert.Multiple(() =>
        {
            Assert.That(invalid.Value!.Success, Is.False);
            Assert.That(invalid.Error, Is.EqualTo(new ContentOperationError(ContentFailureKind.Invalid, "Title is required.", "Title")));
            Assert.That(silent.Error, Is.EqualTo(new ContentOperationError(ContentFailureKind.Refused, "The change was not made.")));
        });
    }

    [Test]
    public async Task UpdateAsync_KeepsTheFieldsNotSent()
    {
        Stored(new OperationForm { Title = "old", Body = "keep", ExpectedVersionNumber = 2 });

        await _setup.Service.UpdateAsync(Caller, "articles", _id, Json("""{"title":"new"}"""), 2);
        var missing = await _setup.Service.UpdateAsync(Caller, "articles", Guid.NewGuid(), Json("{}"));
        var invalid = await _setup.Service.UpdateAsync(Caller, "articles", _id, Json("""{"nope":1}"""));

        await _setup.Articles.Received(1).SaveUpsertAsync(
            Arg.Is<object>(o => ((OperationForm)o).Title == "new" && ((OperationForm)o).Body == "keep" && ((OperationForm)o).ExpectedVersionNumber == 2),
            Arg.Any<CancellationToken>());
        Assert.That((KindOf(missing), KindOf(invalid)), Is.EqualTo(((ContentFailureKind?)ContentFailureKind.NotFound, (ContentFailureKind?)ContentFailureKind.Invalid)));
    }

    [Test]
    public async Task UpdateAsync_ExpectingAnOlderVersion_IsStale_AndATypeWithoutOneSaysSo()
    {
        Stored(new OperationForm { ExpectedVersionNumber = 3 });
        _setup.Notes.GetUpsertViewModelAsync(_id, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>()).Returns(new TwiceContainedForm());

        var stale = await _setup.Service.UpdateAsync(Caller, "articles", _id, Json("{}"), 2);
        var unchecked_ = await _setup.Service.UpdateAsync(Caller, "notes", _id, Json("{}"), 2);

        Assert.That((KindOf(stale), KindOf(unchecked_)), Is.EqualTo(((ContentFailureKind?)ContentFailureKind.Stale, (ContentFailureKind?)ContentFailureKind.NotSupported)));
        await _setup.Articles.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UpdateAsync_InAVariantWithoutADraft_StartsFromTheDefaultVariant()
    {
        _setup.Articles.GetUpsertViewModelAsync(_id, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => _setup.Scope.Current == ContentVariant.Default ? new OperationForm { Title = "en" } : null);

        var result = await _setup.Service.UpdateAsync(French, "articles", _id, Json("""{"body":"fr"}"""));

        Assert.That(result.Success, Is.True);
        await _setup.Articles.Received(1).SaveUpsertAsync(Arg.Is<object>(o => ((OperationForm)o).Title == "en"), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UpdateAsync_FieldsNamingAnotherItem_AreInvalid()
    {
        Stored(new OperationForm { Id = _id, Title = "old" });

        var other = await _setup.Service.UpdateAsync(Caller, "articles", _id, Json($$"""{"ID":"{{Guid.NewGuid()}}"}"""));
        var none = await _setup.Service.UpdateAsync(Caller, "articles", _id, Json("""{"id":null}"""));
        await _setup.Articles.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        var same = await _setup.Service.UpdateAsync(Caller, "articles", _id, Json($$"""{"id":"{{_id}}"}"""));

        Assert.Multiple(() =>
        {
            Assert.That((KindOf(other), other.Error!.Field), Is.EqualTo(((ContentFailureKind?)ContentFailureKind.Invalid, "Id")));
            Assert.That(KindOf(none), Is.EqualTo(ContentFailureKind.Invalid));
            Assert.That(same.Success, Is.True);
        });
    }

    [Test]
    public async Task CreateAsync_FieldsNamingAnItem_AreInvalid_WhateverTheFormCallsItsId()
    {
        _setup.Lists.CreateEmptyUpsertViewModel().Returns(new Models.ContentBlock.ContentBlockUpsertViewModel());

        var article = await _setup.Service.CreateAsync(Caller, "articles", Json($$"""{"id":"{{_id}}"}"""));
        var list = await _setup.Service.CreateAsync(Caller, "lists", Json($$"""{"nodeId":"{{_id}}"}"""));
        await _setup.Articles.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        await _setup.Lists.DidNotReceive().SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>());
        var empty = await _setup.Service.CreateAsync(Caller, "lists", Json($$"""{"nodeId":"{{Guid.Empty}}"}"""));

        Assert.Multiple(() =>
        {
            Assert.That((KindOf(article), article.Error!.Field), Is.EqualTo(((ContentFailureKind?)ContentFailureKind.Invalid, "Id")));
            Assert.That((KindOf(list), list.Error!.Field), Is.EqualTo(((ContentFailureKind?)ContentFailureKind.Invalid, "NodeId")));
            Assert.That(empty.Success, Is.True);
        });
    }

    [Test]
    public async Task CreateAndUpdate_OfAFormWithoutAnId_Save()
    {
        _setup.Notes.GetUpsertViewModelAsync(_id, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>()).Returns(new TwiceContainedForm());

        var created = await _setup.Service.CreateAsync(Caller, "notes", Json("{}"));
        var updated = await _setup.Service.UpdateAsync(Caller, "notes", _id, Json("{}"));

        Assert.That((created.Success, updated.Success), Is.EqualTo((true, true)));
    }

    [Test]
    public async Task DeleteAsync_DefaultVariant_DeletesTheItem_AndReportsWhyItDidNot()
    {
        _setup.Articles.TryDeleteAsync(_id, Arg.Any<CancellationToken>())
            .Returns((true, null, 2), (false, "Still referenced.", 0), (false, null, 0), (false, "Gone.", 0));

        var deleted = await _setup.Service.DeleteAsync(Caller, "articles", _id);
        var referenced = await _setup.Service.DeleteAsync(Caller, "articles", _id);
        var silent = await _setup.Service.DeleteAsync(Caller, "articles", _id);
        _setup.Exists = false;
        var missing = await _setup.Service.DeleteAsync(Caller, "articles", _id);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Value, Is.EqualTo(new ContentDeletion(true, 2)));
            Assert.That((referenced.Value, referenced.Error), Is.EqualTo(((ContentDeletion?)null, new ContentOperationError(ContentFailureKind.Refused, "Still referenced."))));
            Assert.That((silent.Value, silent.Error!.Message), Is.EqualTo((new ContentDeletion(false), "The item could not be deleted.")));
            Assert.That(KindOf(missing), Is.EqualTo(ContentFailureKind.NotFound));
        });
    }

    [Test]
    public async Task DeleteAsync_InATranslation_DeletesOnlyIt_UnlessTheTypeRemovesItems()
    {
        _setup.Articles.DeleteVariantAsync(_id, "fr", "", Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true), new AdminSaveResult(false));
        _setup.Lists.DeleteRemovesItem.Returns(true);
        _setup.Lists.TryDeleteAsync(_id, Arg.Any<CancellationToken>()).Returns((true, null, 0));

        var deleted = await _setup.Service.DeleteAsync(French, "articles", _id);
        var refused = await _setup.Service.DeleteAsync(French, "articles", _id);
        var removed = await _setup.Service.DeleteAsync(French, "lists", _id);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Value, Is.EqualTo(new ContentDeletion(true)));
            Assert.That(refused.Error!.Message, Is.EqualTo("The variant could not be deleted."));
            Assert.That(removed.Success, Is.True);
            Assert.That(_setup.Asked.Select(o => o.Action), Is.EqualTo(new[] { ContentLifecycleAction.DeleteVariant, ContentLifecycleAction.DeleteVariant, ContentLifecycleAction.Delete }));
        });
        await _setup.Articles.DidNotReceive().TryDeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PublishUnpublishAndReview_CallTheHandler_OrSayTheTypeHasNone()
    {
        _setup.Articles.PublishAsync(_id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _setup.Articles.UnpublishAsync(_id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _setup.Articles.ReviewAsync(_id, Arg.Any<ContentLifecycleAction>(), "why", Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        var s = _setup.Service;

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await s.PublishAsync(Caller, "articles", _id)).Success, Is.True);
            Assert.That((await s.UnpublishAsync(Caller, "articles", _id)).Success, Is.True);
            foreach (var action in new[] { "submit", " Approve", "REJECT" })
                Assert.That((await s.ReviewAsync(Caller, "articles", _id, action, "why")).Success, Is.True);
            Assert.That(KindOf(await s.ReviewAsync(Caller, "articles", _id, null, null)), Is.EqualTo(ContentFailureKind.Invalid));
            Assert.That(KindOf(await s.PublishAsync(Caller, "lists", _id)), Is.EqualTo(ContentFailureKind.NotSupported));
            Assert.That(KindOf(await s.UnpublishAsync(Caller, "lists", _id)), Is.EqualTo(ContentFailureKind.NotSupported));
            Assert.That(KindOf(await s.ReviewAsync(Caller, "lists", _id, "submit", null)), Is.EqualTo(ContentFailureKind.NotSupported));
        });
    }

    [Test]
    public async Task GetStateAsync_IsTheSelectedVariants()
    {
        _setup.Articles.GetVariantsAsync(_id, Arg.Any<CancellationToken>()).Returns(
        [
            new ContentVariantSummary("", "", true, false, 5),
            new ContentVariantSummary("fr", "", false, true, 1),
        ]);

        var en = (await _setup.Service.GetStateAsync(Caller, "articles", _id)).Value!;
        var fr = (await _setup.Service.GetStateAsync(French, "articles", _id)).Value!;
        var de = (await _setup.Service.GetStateAsync(Caller with { Culture = "de" }, "articles", _id)).Value!;

        Assert.Multiple(() =>
        {
            Assert.That((en.IsPublished, en.HasDraft, en.CurrentVersionNumber), Is.EqualTo((true, false, (int?)5)));
            Assert.That((fr.IsPublished, fr.HasDraft, fr.CurrentVersionNumber), Is.EqualTo((false, true, (int?)1)));
            Assert.That((de.IsPublished, de.HasDraft, de.CurrentVersionNumber, de.Variants.Count), Is.EqualTo((false, false, (int?)null, 2)));
        });
    }

    [Test]
    public async Task GetStateAsync_OfATypeWithoutVariants_ComesFromTheHistory()
    {
        _setup.Articles.GetVersionHistoryViewModelAsync(_id, Arg.Any<CancellationToken>()).Returns(new VersionHistoryViewModel
        {
            Versions = [new VersionItemViewModel { Version = 2, IsLatest = true, State = ContentVersionState.Draft }, new VersionItemViewModel { Version = 1, IsPublished = true }],
        });

        var state = (await _setup.Service.GetStateAsync(Caller, "articles", _id)).Value!;
        var missing = await _setup.Service.GetStateAsync(Caller, "articles", Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That((state.IsPublished, state.HasDraft, state.CurrentVersionNumber), Is.EqualTo((true, true, (int?)2)));
            Assert.That(KindOf(missing), Is.EqualTo(ContentFailureKind.NotFound));
        });
    }

    [Test]
    public async Task CreateAndDeleteVariant_NameTheCallersVariant()
    {
        var source = Guid.NewGuid();
        _setup.Articles.CreateVariantAsync(_id, "fr", "", source, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _setup.Articles.DeleteVariantAsync(_id, "fr", "", Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        Assert.That(((await _setup.Service.CreateVariantAsync(French, "articles", _id, source)).Success, (await _setup.Service.DeleteVariantAsync(French, "articles", _id)).Success),
            Is.EqualTo((true, true)));
    }

    // ─── children ───────────────────────────────────────────────────────────

    [Test]
    public async Task Children_AreListedReorderedAndMoved_ByTheirContainment()
    {
        var parent = new ContentParent("lists", _id);
        var child = Guid.NewGuid();
        IReadOnlyList<RelatedChild> children = [new RelatedChild(child, "c", ContentVersionState.Draft, 0)];
        _setup.Articles.GetRelatedChildrenAsync("ListId", _id, Arg.Any<CancellationToken>()).Returns(children);
        _setup.Articles.ReorderRelatedAsync("ListId", _id, Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>()).Returns((true, null), (false, null));
        _setup.Articles.MoveRelatedAsync("ListId", child, _id, 1, 3, Arg.Any<CancellationToken>())
            .Returns((true, null), (false, ContentStore<PageDTO>.StaleVersionMessage), (false, null));
        var s = _setup.Service;

        await Assert.MultipleAsync(async () =>
        {
            Assert.That((await s.ListChildrenAsync(Caller, parent, "articles")).Value, Is.EqualTo(children));
            Assert.That((await s.ReorderChildrenAsync(Caller, parent, "articles", [child])).Success, Is.True);
            Assert.That((await s.ReorderChildrenAsync(Caller, parent, "articles", [child])).Error!.Message, Is.EqualTo("The reorder failed."));
            Assert.That((await s.MoveAsync(Caller, parent, "articles", child, 1, 3)).Success, Is.True);
            Assert.That(KindOf(await s.MoveAsync(Caller, parent, "articles", child, 1, 3)), Is.EqualTo(ContentFailureKind.Stale));
            Assert.That((await s.MoveAsync(Caller, parent, "articles", child, 1, 3)).Error!.Message, Is.EqualTo("The move failed."));
        });
    }

    [Test]
    public async Task Containment_MustBeTheOneNamed()
    {
        var s = _setup.Service;

        await Assert.MultipleAsync(async () =>
        {
            Assert.That(KindOf(await s.ListChildrenAsync(Caller, new ContentParent("articles", _id), "lists")), Is.EqualTo(ContentFailureKind.NotSupported));
            Assert.That(KindOf(await s.MoveAsync(Caller, new ContentParent("lists", _id), "notes", _id)), Is.EqualTo(ContentFailureKind.Invalid));
            Assert.That((await s.ListChildrenAsync(Caller, new ContentParent("lists", _id, "Other"), "notes")).Error!.Message, Does.Contain("has no containment 'Other'"));
            Assert.That((await s.ReorderChildrenAsync(Caller, new ContentParent("lists", _id, "otherlistid"), "notes", [])).Error?.Message, Is.EqualTo("The reorder failed."));
            Assert.That(KindOf(await _setup.Bare.ListChildrenAsync(Caller, new ContentParent("lists", _id), "articles")), Is.EqualTo(ContentFailureKind.NotSupported));
        });
    }

    [Test]
    public async Task CreateAsync_UnderAParent_SetsTheRelation()
    {
        var created = await _setup.Service.CreateAsync(Caller, "articles", Json("""{"title":"t"}"""), new ContentParent("lists", _id));
        var ambiguous = await _setup.Service.CreateAsync(Caller, "notes", Json("{}"), new ContentParent("lists", _id));

        Assert.Multiple(() =>
        {
            Assert.That(created.Success, Is.True);
            Assert.That(KindOf(ambiguous), Is.EqualTo(ContentFailureKind.Invalid));
        });
        await _setup.Articles.Received(1).SaveUpsertAsync(Arg.Is<object>(o => ((OperationForm)o).ListId == _id), Arg.Any<CancellationToken>());
    }

    /// <summary>The save writes version 8; whoever reads the item afterwards finds somebody else's version 9.</summary>
    private AdminSaveResult SavesEight(ContentVariant variant = default)
    {
        SavedVersionScope.Report(_id, variant, 8);
        Stored(new OperationForm { ExpectedVersionNumber = 9 });
        return new AdminSaveResult(true, NodeId: _id);
    }

    [Test]
    public async Task Writes_GiveTheVersionNumberTheyWrote_NotALaterOne()
    {
        Stored(new OperationForm { ExpectedVersionNumber = 7 });
        var articles = _setup.Articles;
        articles.SaveUpsertAsync(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(_ => SavesEight());
        articles.PublishAsync(_id, Arg.Any<CancellationToken>()).Returns(_ => SavesEight());
        articles.UnpublishAsync(_id, Arg.Any<CancellationToken>()).Returns(_ => SavesEight());
        articles.ReviewAsync(_id, ContentLifecycleAction.Submit, null, Arg.Any<CancellationToken>()).Returns(_ => SavesEight());
        articles.CreateVariantAsync(_id, "fr", "", null, Arg.Any<CancellationToken>()).Returns(_ => SavesEight(new ContentVariant("fr", "")));
        articles.MoveRelatedAsync(Arg.Any<string>(), _id, Arg.Any<Guid>(), null, null, Arg.Any<CancellationToken>()).Returns(_ => (SavesEight().Success, null));
        var s = _setup.Service;

        int?[] numbers =
        [
            (await s.UpdateAsync(Caller, "articles", _id, Json("{}"))).VersionNumber,
            (await s.CreateAsync(Caller, "articles", Json("{}"))).VersionNumber,
            (await s.PublishAsync(Caller, "articles", _id)).VersionNumber,
            (await s.UnpublishAsync(Caller, "articles", _id)).VersionNumber,
            (await s.ReviewAsync(Caller, "articles", _id, "submit", null)).VersionNumber,
            (await s.CreateVariantAsync(French, "articles", _id)).VersionNumber,
            (await s.MoveAsync(Caller, new ContentParent("lists", Guid.NewGuid()), "articles", _id)).VersionNumber,
        ];

        Assert.That(numbers, Is.All.EqualTo(8));
    }

    [Test]
    public async Task Writes_ThatFail_OrReportNothing_GiveNoVersionNumber()
    {
        _setup.Articles.PublishAsync(_id, Arg.Any<CancellationToken>()).Returns(
            _ => { SavesEight(); return new AdminSaveResult(false, "No."); },
            _ => new AdminSaveResult(true));

        var failed = await _setup.Service.PublishAsync(Caller, "articles", _id);
        var silent = await _setup.Service.PublishAsync(Caller, "articles", _id);

        Assert.That((failed.VersionNumber, silent.VersionNumber), Is.EqualTo(((int?)null, (int?)null)));
    }
}
