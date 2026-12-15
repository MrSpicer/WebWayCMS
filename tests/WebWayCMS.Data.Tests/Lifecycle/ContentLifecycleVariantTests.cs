using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Tests.Lifecycle;

/// <summary>A guard sees the variant an action writes: the operation's own, else the ambient write variant.</summary>
[TestFixture]
public class ContentLifecycleVariantTests
{
    private static ContentVariant Fr => new("fr", string.Empty);

    private static (ContentLifecycle Lifecycle, IContentLifecycleGuard Guard, ContentVariantScope Scope) Build(bool withScope = true)
    {
        var guard = Substitute.For<IContentLifecycleGuard>();
        guard.CheckAsync(Arg.Any<ContentLifecycleRequest>(), Arg.Any<CancellationToken>()).Returns(ContentGuardDecision.Allow);
        var scope = new ContentVariantScope();
        var services = new ServiceCollection();
        services.AddSingleton(guard);
        if (withScope)
            services.AddSingleton<IContentVariantScope>(scope);
        var provider = services.BuildServiceProvider();
        var lifecycle = new ContentLifecycle(TestContexts.Cms(TestContexts.NewDb()), new DefaultContentActorContext(),
            provider, provider.GetRequiredService<IServiceScopeFactory>());
        return (lifecycle, guard, scope);
    }

    [Test]
    public async Task AuthorizeAsync_NoVariantNamed_UsesTheAmbientWriteVariant()
    {
        var (lifecycle, guard, scope) = Build();

        using (scope.Use(Fr))
            await lifecycle.AuthorizeAsync(new ContentOperation(ContentLifecycleAction.Publish, "pages", Guid.NewGuid()));

        await guard.Received(1).CheckAsync(Arg.Is<ContentLifecycleRequest>(r => r.Variant == Fr), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunAsync_NamedVariant_WinsOverTheAmbientOne()
    {
        var (lifecycle, guard, scope) = Build();
        var de = new ContentVariant("de", string.Empty);

        using (scope.Use(Fr))
            await lifecycle.RunAsync(new ContentOperation(ContentLifecycleAction.Save, "pages", Guid.NewGuid(), Variant: de),
                _ => Task.FromResult(true), _ => false);

        await guard.Received(1).CheckAsync(Arg.Is<ContentLifecycleRequest>(r => r.Variant == de), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task RunAsync_NoScopeRegistered_ReportsTheDefaultVariant()
    {
        var (lifecycle, guard, _) = Build(withScope: false);

        await lifecycle.RunAsync(new ContentOperation(ContentLifecycleAction.Save, "pages", Guid.NewGuid()),
            _ => Task.FromResult(true), _ => false);

        await guard.Received(1).CheckAsync(
            Arg.Is<ContentLifecycleRequest>(r => r.Variant == ContentVariant.Default), Arg.Any<CancellationToken>());
    }
}
