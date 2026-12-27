using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WebWayCMS.ContentDelivery;

/// <summary>Logs an unexpected failure and answers it with a problem document, not the host's error page.</summary>
internal sealed class ContentDeliveryExceptionFilter : IExceptionFilter
{
    public const string Failed = "The request failed unexpectedly.";

    public void OnException(ExceptionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.HttpContext.RequestAborted.IsCancellationRequested)
            return;
        Serilog.Log.ForContext<ContentDeliveryExceptionFilter>().Error(context.Exception, "A content delivery request failed");
        context.Result = ContentDeliveryProblems.Result(StatusCodes.Status500InternalServerError, Failed);
        context.ExceptionHandled = true;
    }
}
