using Microsoft.AspNetCore.Builder;

namespace WebWayCMS.Startup;

/// <summary>One registered pipeline step (a singleton per step; see <see cref="IWebWayCmsBuilder.AddPipelineStep"/>).</summary>
internal sealed record CmsPipelineStep(CmsPipelinePosition Position, Action<WebApplication> Configure);
