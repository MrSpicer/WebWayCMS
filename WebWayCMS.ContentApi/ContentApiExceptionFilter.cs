using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WebWayCMS.ContentApi;

/// <summary>Logs an unexpected failure and answers it with a problem document, not the host's error page.</summary>
internal sealed class ContentApiExceptionFilter : IExceptionFilter
{
    public const string Failed = "The request failed unexpectedly. The host's log has the details.";

    public void OnException(ExceptionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.HttpContext.RequestAborted.IsCancellationRequested)
            return;
        Serilog.Log.ForContext<ContentApiExceptionFilter>().Error(context.Exception, "A content API request failed");
        context.Result = ContentApiProblems.Result(StatusCodes.Status500InternalServerError, Failed);
        context.ExceptionHandled = true;
    }
}
