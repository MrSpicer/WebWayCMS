using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NSubstitute;

using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.ContentDelivery.Tests;

/// <summary>The API's controller, middleware and CORS step behind a real server, over substituted readers. Every caller is signed in.</summary>
internal sealed class DeliveryHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private DeliveryHost(WebApplication app, HttpClient client)
    {
        _app = app;
        Client = client;
    }

    public HttpClient Client { get; }
    public IContentDeliveryReader Content { get; private init; } = null!;
    public IPageDeliveryReader Pages { get; private init; } = null!;
    public ISiteSettings Settings { get; private init; } = null!;
    public ContentDeliveryOptions Options { get; private init; } = null!;

    /// <summary>Whether the last request ended up signed in, and the language it was marked with.</summary>
    public (bool SignedIn, object? Culture) Seen { get; private set; }

    public static async Task<DeliveryHost> StartAsync()
    {
        var content = Substitute.For<IContentDeliveryReader>();
        content.GetTypes().Returns([]);
        var pages = Substitute.For<IPageDeliveryReader>();
        var settings = Substitute.For<ISiteSettings>();
        settings.Get(Arg.Any<string>()).Returns((string?)null);
        var site = Substitute.For<ISiteContext>();
        site.Cultures.Returns([new("en", true, 0), new("fr", false, 1), new("de", false, 2, IsPublic: false)]);
        var options = new ContentDeliveryOptions { Enabled = true, AllowedOrigins = ["https://one.example", "https://two.example/"] };
        var monitor = Substitute.For<IOptionsMonitor<ContentDeliveryOptions>>();
        monitor.CurrentValue.Returns(options);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(ContentDeliveryController).Assembly);
        builder.Services.AddAuthorization();
        builder.Services.AddCors();
        builder.Services.AddContentDeliveryDocument();
        builder.Services.AddScoped<ContentDeliveryExceptionFilter>();
        builder.Services.AddSingleton(content);
        builder.Services.AddSingleton(pages);
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton(site);
        builder.Services.AddSingleton(monitor);
        var app = builder.Build();
        DeliveryHost host = null!;
        app.Use(async (context, next) =>
        {
            context.User = new(new System.Security.Claims.ClaimsIdentity("Test"));
            // Kept before the answer is sent, which is when the test goes on.
            context.Response.OnStarting(() =>
            {
                host.Seen = (context.User.Identity!.IsAuthenticated, context.Items[CmsRequestCulture.ItemKey]);
                return Task.CompletedTask;
            });
            // As response compression does.
            context.Response.Headers.Vary = "Accept-Encoding";
            await next(context);
        });
        app.UseMiddleware<ContentDeliveryMiddleware>();
        app.UseMiddleware<CorsMiddleware>(ContentDeliveryCors.Policy(monitor));
        app.UseRouting();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return host = new DeliveryHost(app, new HttpClient { BaseAddress = new Uri(app.Urls.Single()) })
        {
            Content = content, Pages = pages, Settings = settings, Options = options,
        };
    }

    public Task<HttpResponseMessage> SendAsync(string method, string path, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        foreach (var (name, value) in headers)
            request.Headers.TryAddWithoutValidation(name, value);
        return Client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
