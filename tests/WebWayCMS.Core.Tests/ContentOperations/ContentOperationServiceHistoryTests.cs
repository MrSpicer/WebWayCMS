using Microsoft.AspNetCore.Http;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.RecycleBin;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Models.Shared;
using WebWayCMS.Services.ContentOperations;
using WebWayCMS.Services.RecycleBin;

namespace WebWayCMS.Core.Tests.ContentOperations;

/// <summary>Versions and the recycle bin.</summary>
[TestFixture]
public class ContentOperationServiceHistoryTests
{
    private static readonly ContentOperationCaller Caller = OperationSetup.Caller;
    private OperationSetup _setup = null!;
    private Guid _id;

    [SetUp]
    public void SetUp()
    {
        _setup = new OperationSetup();
        _id = _setup.Node;
    }

    [Test]
    public async Task ATypeWithoutHistory_SaysSo()
    {
        var s = _setup.Service;

        Assert.That(new[]
        {
            (await s.ListVersionsAsync(Caller, "lists", _id)).Error!.Kind,
            (await s.GetVersionAsync(Caller, "lists", _id)).Error!.Kind,
            (await s.RestoreVersionAsync(Caller, "lists", _id)).Error!.Kind,
            (await s.DeleteVersionAsync(Caller, "lists", _id)).Error!.Kind,
        }, Is.All.EqualTo(ContentFailureKind.NotSupported));
    }

    [Test]
    public async Task ListVersionsAsync_IsRestrictedToTheCallersVariant()
    {
        _setup.Articles.GetVersionHistoryViewModelAsync(_id, Arg.Any<CancellationToken>()).Returns(new VersionHistoryViewModel
        {
            Versions = [new VersionItemViewModel { Version = 1, Culture = "", Segment = "" }, new VersionItemViewModel { Version = 1, Culture = "fr", Segment = "" }],
        });

        var french = await _setup.Service.ListVersionsAsync(Caller with { Culture = "fr" }, "articles", _id);
        var missing = await _setup.Service.ListVersionsAsync(Caller, "articles", Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(french.Value!.Versions.Select(v => v.Culture), Is.EqualTo(new[] { "fr" }));
            Assert.That(missing.Error!.Kind, Is.EqualTo(ContentFailureKind.NotFound));
        });
    }

    [Test]
    public async Task GetVersionAsync_HidesFieldsByTheVersionsItem()
    {
        var version = Guid.NewGuid();
        _setup.Hidden = [nameof(OperationForm.Body)];
        _setup.Articles.GetRestoreVersionViewModelAsync(version, Arg.Any<CancellationToken>()).Returns(new OperationForm { Body = "secret" });
        _setup.Articles.GetRestoreVersionViewModelAsync(_id, Arg.Any<CancellationToken>()).Returns((object?)null);

        var found = await _setup.Service.GetVersionAsync(Caller, "articles", version);
        var missing = await _setup.Service.GetVersionAsync(Caller, "articles", _id);

        Assert.Multiple(() =>
        {
            Assert.That(((OperationForm)found.Value!).Body, Is.Null);
            Assert.That(found.HiddenFields, Is.EqualTo(new[] { "body" }));
            Assert.That(missing.Error, Is.EqualTo(ContentOperationRules.VersionNotFound(_id)));
        });
        await _setup.Fields.Received(1).ForFormAsync("articles", _setup.Node, typeof(OperationForm), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RestoreVersionAsync_PassesTheExpectedVersion_AndReportsAMissingOne()
    {
        _setup.Articles.RestoreVersionAsync(_id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(false, IAdminCrudHandler.VersionNotFoundMessage));
        _setup.Articles.RestoreVersionAsync(_id, 4, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        var restored = await _setup.Service.RestoreVersionAsync(Caller, "articles", _id, 4);
        var missing = await _setup.Service.RestoreVersionAsync(Caller, "articles", _id);

        Assert.Multiple(() =>
        {
            Assert.That(restored.Success, Is.True);
            Assert.That(missing.Error, Is.EqualTo(ContentOperationRules.VersionNotFound(_id)));
        });
    }

    [Test]
    public async Task RestoreVersionAsync_NamesTheVersionsItem_WhenItCan()
    {
        _setup.Articles.RestoreVersionAsync(_id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));

        var restored = await _setup.Service.RestoreVersionAsync(Caller, "articles", _id);
        var bare = await _setup.Bare.RestoreVersionAsync(Caller, "articles", _id);

        Assert.That((restored.NodeId, bare.NodeId), Is.EqualTo(((Guid?)_setup.Node, (Guid?)null)));
    }

    [Test]
    public async Task RestoreVersionAsync_GivesTheVersionNumber_InTheRestoredVersionsVariant()
    {
        var french = new ContentVariant("fr", "");
        _setup.Items.VariantOfVersionAsync(_id, Arg.Any<CancellationToken>()).Returns(french);
        _setup.Articles.RestoreVersionAsync(_id, Arg.Any<CancellationToken>()).Returns(new AdminSaveResult(true));
        _setup.Articles.GetUpsertViewModelAsync(_setup.Node, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(_ => new OperationForm { ExpectedVersionNumber = _setup.Scope.Current == french ? 8 : 3 });

        var restored = await _setup.Service.RestoreVersionAsync(Caller, "articles", _id);

        Assert.That(restored.VersionNumber, Is.EqualTo(8));
    }

    [Test]
    public async Task DeleteVersionAsync_TellsAKeptVersionFromAMissingOne()
    {
        _setup.Articles.TryDeleteVersionAsync(_id, Arg.Any<CancellationToken>()).Returns(
            (true, null), (false, IAdminCrudHandler.VersionNotDeletedMessage), (false, "Refused."), (false, null), (false, IAdminCrudHandler.VersionNotDeletedMessage));
        var s = _setup.Service;

        var deleted = await s.DeleteVersionAsync(Caller, "articles", _id);
        var kept = await s.DeleteVersionAsync(Caller, "articles", _id);
        var refused = await s.DeleteVersionAsync(Caller, "articles", _id);
        var silent = await s.DeleteVersionAsync(Caller, "articles", _id);
        _setup.Exists = false;
        var missing = await s.DeleteVersionAsync(Caller, "articles", _id);

        Assert.Multiple(() =>
        {
            Assert.That(deleted.Value!.Deleted, Is.True);
            Assert.That((kept.Value!.Deleted, kept.Error!.Kind), Is.EqualTo((false, ContentFailureKind.Refused)));
            Assert.That((refused.Value, refused.Error!.Message), Is.EqualTo(((ContentDeletion?)null, "Refused.")));
            Assert.That(silent.Error!.Message, Is.EqualTo("The version could not be deleted."));
            Assert.That(missing.Error!.Kind, Is.EqualTo(ContentFailureKind.NotFound));
        });
    }

    [Test]
    public async Task ListDeletedAsync_PagesTheBin_WithinTheLimits()
    {
        var entry = new RecycleBinEntryDTO { Id = _id, NodeId = _id, ContentTypeKey = "articles", Title = "T" };
        _setup.Bin.ListAsync(Arg.Any<RecycleBinListQuery>(), Arg.Any<CancellationToken>()).Returns(new RecycleBinPage([entry], 3));

        var page = await _setup.Service.ListDeletedAsync(Caller, " ", -1, 5000);

        Assert.Multiple(() =>
        {
            Assert.That((page.Value!.Total, page.Value.Skip, page.Value.Take), Is.EqualTo((3, 0, ContentOperationService.MaxDeletedTake)));
            Assert.That((page.Value.Items[0].EntryId, page.Value.Items[0].ItemCount), Is.EqualTo((_id, 1)));
        });
        await _setup.Bin.Received(1).ListAsync(new RecycleBinListQuery(null, 0, ContentOperationService.MaxDeletedTake), Arg.Any<CancellationToken>());
        await Assert.ThatAsync(async () => await _setup.Bare.ListDeletedAsync(Caller, null, 0, 1), Throws.InvalidOperationException);
    }

    [Test]
    public async Task RestoreDeletedAsync_PlacesTheItem_AndTellsWhatIsMissing()
    {
        var parent = Guid.NewGuid();
        _setup.Bin.RestoreAsync(_id, Arg.Any<RestoredParent?>(), Arg.Any<CancellationToken>()).Returns(
            new RecycleBinRestoreResult(true, Notice: "renamed", NodeId: _id),
            new RecycleBinRestoreResult(true),
            new RecycleBinRestoreResult(false, "Its parent is gone.", NeedsParent: true),
            new RecycleBinRestoreResult(false, RecycleBinStore.NotInBinMessage),
            new RecycleBinRestoreResult(false));
        var s = _setup.Service;

        var restored = await s.RestoreDeletedAsync(Caller, _id, parent);
        var top = await s.RestoreDeletedAsync(Caller, _id, toTopLevel: true);
        var orphan = await s.RestoreDeletedAsync(Caller, _id);
        var missing = await s.RestoreDeletedAsync(Caller, _id);
        var silent = await s.RestoreDeletedAsync(Caller, _id);

        Assert.Multiple(() =>
        {
            Assert.That(restored.Value, Is.EqualTo(new RestoredContent(_id, "renamed")));
            Assert.That(top.Value!.NodeId, Is.EqualTo(Guid.Empty));
            Assert.That(orphan.Error, Is.EqualTo(new ContentOperationError(ContentFailureKind.Refused,
                "Its parent is gone. Pass newParentId (or toTopLevel when its type needs no parent).")));
            Assert.That(missing.Error!.Kind, Is.EqualTo(ContentFailureKind.NotFound));
            Assert.That(silent.Error!.Message, Is.EqualTo("It could not be restored."));
        });
        await _setup.Bin.Received(1).RestoreAsync(_id, new RestoredParent(parent), Arg.Any<CancellationToken>());
        await _setup.Bin.Received(1).RestoreAsync(_id, new RestoredParent(null), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PurgeAndEmpty_AnswerWhatWasDeleted()
    {
        _setup.Bin.PurgeAsync(_id, Arg.Any<CancellationToken>()).Returns((true, null), (false, RecycleBinStore.NotInBinMessage), (false, null));
        _setup.Bin.EmptyAsync(ct: Arg.Any<CancellationToken>()).Returns((3, 1));
        var s = _setup.Service;

        var purged = await s.PurgeDeletedAsync(Caller, _id);
        var missing = await s.PurgeDeletedAsync(Caller, _id);
        var silent = await s.PurgeDeletedAsync(Caller, _id);
        var emptied = await s.EmptyRecycleBinAsync(Caller);
        _setup.Granted = r => r.Permission != KernelPermissions.EmptyRecycleBin;
        var refused = await s.EmptyRecycleBinAsync(Caller);

        Assert.Multiple(() =>
        {
            Assert.That(purged.Value!.Deleted, Is.True);
            Assert.That(missing.Error!.Kind, Is.EqualTo(ContentFailureKind.NotFound));
            Assert.That(silent.Error!.Message, Is.EqualTo(RecycleBinStore.PurgeFailedMessage));
            Assert.That(emptied.Value, Is.EqualTo(new RecycleBinPurge(3, 1)));
            Assert.That(refused.Error!.Kind, Is.EqualTo(ContentFailureKind.Forbidden));
        });
        await _setup.Bin.Received(1).EmptyAsync(ct: Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RestoreVersionAsync_GivesTheVersionNumberItWrote_NotALaterOne()
    {
        var french = new ContentVariant("fr", "");
        _setup.Items.VariantOfVersionAsync(_id, Arg.Any<CancellationToken>()).Returns(french);
        _setup.Articles.RestoreVersionAsync(_id, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            SavedVersionScope.Report(_setup.Node, french, 8);
            return new AdminSaveResult(true);
        });
        _setup.Articles.GetUpsertViewModelAsync(_setup.Node, Arg.Any<IQueryCollection>(), Arg.Any<CancellationToken>())
            .Returns(new OperationForm { ExpectedVersionNumber = 9 });

        Assert.That((await _setup.Service.RestoreVersionAsync(Caller, "articles", _id)).VersionNumber, Is.EqualTo(8));
    }
}
