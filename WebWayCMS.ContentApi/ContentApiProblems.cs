using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi;

/// <summary>The API's errors: problem documents (RFC 9457), with the message in <c>detail</c> and field errors in <c>errors</c>.</summary>
internal static class ContentApiProblems
{
    private const string ContentType = "application/problem+json";

    /// <summary>The status of a failure; a stale version is 412 when <c>If-Match</c> asked for the check, else 409.</summary>
    public static int StatusOf(ContentFailureKind kind, bool ifMatch) => kind switch
    {
        ContentFailureKind.NotFound => StatusCodes.Status404NotFound,
        ContentFailureKind.Forbidden => StatusCodes.Status403Forbidden,
        ContentFailureKind.Stale => ifMatch ? StatusCodes.Status412PreconditionFailed : StatusCodes.Status409Conflict,
        ContentFailureKind.Refused => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };

    public static ObjectResult Result(int status, string detail, string? field = null)
    {
        var problem = Create(status, detail);
        if (field != null)
            problem.Extensions["errors"] = new Dictionary<string, string[]> { [JsonNamingPolicy.CamelCase.ConvertName(field)] = [detail] };
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { ContentType } };
    }

    /// <summary>Writes the problem document of the status <paramref name="response"/> already has.</summary>
    public static Task WriteAsync(HttpResponse response, string detail)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers.CacheControl = "no-store";
        return response.WriteAsJsonAsync(Create(response.StatusCode, detail), ContentApiJson.Options, ContentType);
    }

    private static ProblemDetails Create(int status, string detail)
        => new() { Status = status, Title = ReasonPhrases.GetReasonPhrase(status), Detail = detail };
}
