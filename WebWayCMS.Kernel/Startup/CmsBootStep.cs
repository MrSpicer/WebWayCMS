namespace WebWayCMS.Startup;

/// <summary>One registered boot step (a singleton per step; see <see cref="IWebWayCmsBuilder.AddBootStep"/>).</summary>
internal sealed record CmsBootStep(
    CmsBootPosition Position,
    string Name,
    Func<IServiceProvider, CancellationToken, Task> RunAsync,
    CmsBootStepScope Scope = CmsBootStepScope.EachSite);
