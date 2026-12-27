using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace WebWayCMS.ContentDelivery;

/// <summary>The API's errors: problem documents (RFC 9457). Their texts are for programs, so they stay English.</summary>
internal static class ContentDeliveryProblems
{
    private const string ContentType = "application/problem+json";

    public static ObjectResult Result(int status, string detail)
        => new(Create(status, detail)) { StatusCode = status, ContentTypes = { ContentType } };

    /// <summary>Answers the request with the problem.</summary>
    public static Task WriteAsync(HttpResponse response, int status, string detail)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.StatusCode = status;
        response.Headers.CacheControl = "no-store";
        return response.WriteAsJsonAsync(Create(status, detail), ContentDeliveryJson.Options, ContentType);
    }

    private static ProblemDetails Create(int status, string detail)
        => new() { Status = status, Title = ReasonPhrases.GetReasonPhrase(status), Detail = detail };
}
