using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Registrations;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>A new registration row is saved and published as two system actions through the lifecycle gate.</summary>
[TestFixture]
public class VersionedRegistrationSyncTargetLifecycleTests
{
    private static ContentTypeRegistrationDTO New(string key) => new()
    {
        Version = new ContentVersion { Title = key, Slug = key },
        ContentTypeKey = key,
        ClrTypeName = "Clr." + key,
        DisplayName = key,
        PluralDisplayName = key + "s",
    };

    [Test]
    public async Task InsertAsync_SavesThenPublishes_AsTheSystem_UnderTheTablesKey()
    {
        using var ctx = TestContexts.Cms(TestContexts.NewDb());
        var lifecycle = new CapturingContentLifecycle();
        var target = new VersionedRegistrationSyncTarget<ContentTypeRegistrationDTO>(
            ctx, TestStore.Create<ContentTypeRegistrationDTO>(ctx, "contenttypes"), r => r.ContentTypeKey, lifecycle, "contenttypes");

        var result = await target.InsertAsync(New("pages"));

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(lifecycle.Runs.Select(r => r.AsSystem), Is.All.True);
            Assert.That(lifecycle.Runs.Select(r => (r.Operation.Action, r.Operation.ContentTypeKey)), Is.EqualTo(new[]
            {
                (ContentLifecycleAction.Save, "contenttypes"),
                (ContentLifecycleAction.Publish, "contenttypes")
            }));
            Assert.That(lifecycle.Runs[1].Operation.NodeId, Is.Not.Null.And.Not.EqualTo(Guid.Empty));
        });
    }

    [Test]
    public async Task InsertAsync_Denied_ReturnsTheReason_AndWritesNothing()
    {
        using var ctx = TestContexts.Cms(TestContexts.NewDb());
        var lifecycle = new CapturingContentLifecycle { DenyReason = "No." };
        var target = new VersionedRegistrationSyncTarget<ContentTypeRegistrationDTO>(
            ctx, TestStore.Create<ContentTypeRegistrationDTO>(ctx, "contenttypes"), r => r.ContentTypeKey, lifecycle);

        var result = await target.InsertAsync(New("pages"));

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo((false, (string?)"No.")));
            Assert.That(lifecycle.Runs.Single().Operation.ContentTypeKey, Is.EqualTo(nameof(ContentTypeRegistrationDTO)));
            Assert.That(ctx.Set<ContentTypeRegistrationDTO>().Count(), Is.Zero);
        });
    }

    [Test]
    public async Task InsertAsync_PublishDenied_ReturnsTheReason()
    {
        using var ctx = TestContexts.Cms(TestContexts.NewDb());
        var lifecycle = new PublishDenyingLifecycle();
        var target = new VersionedRegistrationSyncTarget<ContentTypeRegistrationDTO>(
            ctx, TestStore.Create<ContentTypeRegistrationDTO>(ctx, "contenttypes"), r => r.ContentTypeKey, lifecycle, "contenttypes");

        var result = await target.InsertAsync(New("pages"));

        Assert.That(result, Is.EqualTo((false, (string?)"No publish.")));
    }

    /// <summary>Lets the save through and refuses the publish.</summary>
    private sealed class PublishDenyingLifecycle : IContentLifecycle
    {
        public Task<ContentGuardDecision> AuthorizeAsync(ContentOperation operation, CancellationToken ct = default)
            => Task.FromResult(ContentGuardDecision.Allow);

        public Task<T> RunAsync<T>(ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
            => RunAsSystemAsync(operation, work, denied, ct);

        public Task<T> RunAsSystemAsync<T>(ContentOperation operation, Func<CancellationToken, Task<T>> work, Func<string, T> denied, CancellationToken ct = default)
            => operation.Action == ContentLifecycleAction.Publish ? Task.FromResult(denied("No publish.")) : work(ct);
    }
}
