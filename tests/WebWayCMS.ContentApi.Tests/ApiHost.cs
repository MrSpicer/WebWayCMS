using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NSubstitute;

using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Settings;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi.Tests;

/// <summary>
/// The API's own controllers and filters behind a real server on a free loopback port, over a substituted
/// <see cref="IContentOperations"/>. The header <c>X-Test-Token</c> signs in by token; without it the caller has a cookie.
/// </summary>
internal sealed class ApiHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private ApiHost(WebApplication app, HttpClient client)
    {
        _app = app;
        Client = client;
    }

    public HttpClient Client { get; }
    public IContentOperations Operations { get; private init; } = null!;
    public IAntiforgery Antiforgery { get; private init; } = null!;
    public ISiteSettings Settings { get; private init; } = null!;
    public ContentApiOptions Options { get; private init; } = null!;

    public static async Task<ApiHost> StartAsync()
    {
        var operations = Substitute.For<IContentOperations>();
        var antiforgery = Substitute.For<IAntiforgery>();
        antiforgery.IsRequestValidAsync(Arg.Any<HttpContext>()).Returns(true);
        var settings = Substitute.For<ISiteSettings>();
        settings.Get(Arg.Any<string>()).Returns((string?)null);
        var options = new ContentApiOptions { Enabled = true };
        var monitor = Substitute.For<IOptionsMonitor<ContentApiOptions>>();
        monitor.CurrentValue.Returns(options);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(ContentApiController).Assembly);
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestSignIn>("Test", null);
        builder.Services.AddAuthorization(o => o.AddPolicy(ContentApiController.PolicyName, p => p.RequireAuthenticatedUser()));
        builder.Services.AddContentApiDocument();
        builder.Services.AddScoped<ContentApiRequestFilter>();
        builder.Services.AddScoped<ContentApiExceptionFilter>();
        builder.Services.AddSingleton(operations);
        builder.Services.AddSingleton(antiforgery);
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton(monitor);
        var app = builder.Build();
        app.UsePathBase("/cms");
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return new ApiHost(app, new HttpClient { BaseAddress = new Uri(app.Urls.Single()) })
        {
            Operations = operations,
            Antiforgery = antiforgery,
            Settings = settings,
            Options = options,
        };
    }

    public Task<HttpResponseMessage> SendAsync(string method, string path, string? json = null, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (json != null)
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        foreach (var (name, value) in headers)
            request.Headers.TryAddWithoutValidation(name, value);
        return Client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    private sealed class TestSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "u1") };
            if (Request.Headers.ContainsKey("X-Test-Token"))
                claims.Add(new Claim(PermissionSubject.TokenIdClaim, Guid.NewGuid().ToString()));
            var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(user, "Test")));
        }
    }
}
