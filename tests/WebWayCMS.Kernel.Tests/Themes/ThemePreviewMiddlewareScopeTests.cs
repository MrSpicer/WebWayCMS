using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Data.Models;
using WebWayCMS.Routing;
using WebWayCMS.Services.Themes;

namespace WebWayCMS.Kernel.Tests.Themes;

/// <summary>Activates the middleware as the pipeline does, with the scope validation of a Development host.</summary>
[TestFixture]
public class ThemePreviewMiddlewareScopeTests
{
    [Test]
    public async Task Pipeline_ScopedResolver_EachPreviewUsesItsOwnRequestsResolver()
    {
        var used = new List<IPageThemeResolver>();
        var services = new ServiceCollection();
        services.AddSingleton<IThemeContext, ThemeContext>();
        services.AddSingleton(used);
        services.AddScoped<IPageThemeResolver, RecordingResolver>();
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var app = new ApplicationBuilder(provider);
        app.UseMiddleware<ThemePreviewMiddleware>();
        app.Run(_ => Task.CompletedTask);
        var pipeline = app.Build();

        for (var i = 0; i < 2; i++)
        {
            await using var scope = provider.CreateAsyncScope();
            await pipeline(Preview(scope.ServiceProvider));
            Assert.That(used, Has.Count.EqualTo(i + 1));
            Assert.That(used[i], Is.SameAs(scope.ServiceProvider.GetRequiredService<IPageThemeResolver>()));
        }

        Assert.That(used[0], Is.Not.SameAs(used[1]));
    }

    private static DefaultHttpContext Preview(IServiceProvider requestServices)
    {
        var id = Guid.NewGuid();
        var context = new DefaultHttpContext
        {
            RequestServices = requestServices,
            Request = { Path = PreviewConstants.PathPrefix + "/" + id }
        };
        context.Items[CMSRouteTransformer.PageDataItemKey] =
            new PageDTO { Version = new ContentVersion { NodeId = id, Node = new ContentNode { Id = id } } };
        return context;
    }

    private sealed class RecordingResolver(List<IPageThemeResolver> used) : IPageThemeResolver
    {
        public Task<string?> ResolvePageThemeAsync(Guid? pageNodeId, bool isLayout = false, CancellationToken ct = default)
        {
            used.Add(this);
            return Task.FromResult<string?>("Theme");
        }
    }
}
