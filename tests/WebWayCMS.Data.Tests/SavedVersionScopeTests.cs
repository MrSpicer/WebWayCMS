using NUnit.Framework;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests;

/// <summary>What <see cref="ContentStore{T}"/> tells the open <see cref="SavedVersionScope"/>.</summary>
[TestFixture]
public class SavedVersionScopeTests
{
    private static readonly ContentVariant French = new("fr", string.Empty);

    private CmsDbContext _ctx = null!;
    private ContentStore<ContentBlockDTO> _store = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = TestContexts.Cms(TestContexts.NewDb());
        _store = new ContentStore<ContentBlockDTO>(
            _ctx, new TestReadContext(ContentReadMode.Published), new ChangeSetScope(_ctx, new DefaultContentUserContext()),
            new DefaultContentUserContext(), "contentblocks");
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    private static ContentBlockDTO NewBlock() => new()
    {
        Content = "c",
        Version = new ContentVersion { Title = "T", Slug = "", Node = new ContentNode() }
    };

    private static async Task<int?> NumberAsync(Guid nodeId, Func<Task<ContentWriteResult>> write, ContentVariant variant = default)
    {
        using var saved = SavedVersionScope.Begin();
        Assert.That((await write()).Success, Is.True);
        return saved.NumberOf(nodeId, variant);
    }

    private async Task<ContentWriteResult> EditAsync(Guid nodeId)
        => await _store.SaveDraftAsync((await _store.GetCurrentDraftAsync(nodeId))! with { Content = "x" }, null);

    [Test]
    public async Task EveryWrite_ReportsTheCurrentDraftsNumber()
    {
        var id = Guid.NewGuid();
        Assert.That(await NumberAsync(id, () => _store.CreateWithNodeIdAsync(NewBlock(), id)), Is.Zero);
        var first = (await _store.GetCurrentDraftAsync(id))!.VersionId;

        int?[] numbers =
        [
            await NumberAsync(id, () => EditAsync(id)),
            await NumberAsync(id, () => _store.ReviewAsync(id, ContentLifecycleAction.Submit)),
            await NumberAsync(id, () => _store.PublishAsync(id)),
            await NumberAsync(id, () => _store.PublishAsync(id)),
            await NumberAsync(id, () => _store.UnpublishAsync(id)),
            await NumberAsync(id, () => _store.UnpublishAsync(id)),
        ];
        Assert.That(numbers, Is.All.EqualTo(1), "these change the version in place, or nothing");

        Assert.That(await NumberAsync(id, () => _store.RestoreAsync(first)), Is.EqualTo(2));
        var current = (await _store.GetCurrentDraftAsync(id))!.VersionId;
        Assert.That(await NumberAsync(id, () => _store.RestoreAsync(current)), Is.EqualTo(2), "already current");
        Assert.That(await NumberAsync(id, () => _store.CreateVariantAsync(id, French), French), Is.Zero);
        Assert.That(await NumberAsync(id, () => _store.CreateVariantAsync(id, French), French), Is.Zero, "already there");
    }

    [Test]
    public async Task Scope_KnowsOnlyItsOwnFlowsWrites()
    {
        var id = (await _store.SaveDraftAsync(NewBlock(), null)).NodeId;

        using var saved = SavedVersionScope.Begin();
        using (var inner = SavedVersionScope.Begin())
        {
            await EditAsync(id);
            Assert.That(inner.NumberOf(id, ContentVariant.Default), Is.EqualTo(1));
        }
        Assert.That(saved.NumberOf(id, ContentVariant.Default), Is.Null, "another scope's");

        await EditAsync(id);
        Assert.That((saved.NumberOf(id, ContentVariant.Default), saved.NumberOf(id, French), saved.NumberOf(Guid.NewGuid(), default)),
            Is.EqualTo(((int?)2, (int?)null, (int?)null)));
    }
}
