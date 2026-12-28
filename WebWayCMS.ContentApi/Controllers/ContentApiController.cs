using System.Text.Json;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

using WebWayCMS.Content;
using WebWayCMS.ContentApi.Models;
using WebWayCMS.Controllers;
using WebWayCMS.Services.ContentOperations;

namespace WebWayCMS.ContentApi;

/// <summary>
/// What every endpoint of the management API shares: who may call, and how an answer of <see cref="IContentOperations"/> becomes
/// a response. The endpoints hold no rules of their own.
/// </summary>
[ApiController]
[AdminHostOnly]
[Authorize(Policy = PolicyName)]
// ContentApiRequestFilter asks for the token itself, of cookie callers only.
[IgnoreAntiforgeryToken]
[ServiceFilter<ContentApiRequestFilter>]
[ServiceFilter<ContentApiExceptionFilter>]
[ApiExplorerSettings(GroupName = GroupName)]
public abstract class ContentApiController : ControllerBase
{
    /// <summary>The authorization policy of every endpoint.</summary>
    public const string PolicyName = "wwc.contentapi";

    /// <summary>The API explorer group, which keeps the endpoints out of a host's own OpenAPI documents.</summary>
    public const string GroupName = "webwaycms-content";

    /// <summary>The path every endpoint is below.</summary>
    public const string BasePath = "/api/content";

    /// <summary>The header naming the fields of an answer that are empty because the caller may not view them.</summary>
    public const string HiddenFieldsHeader = "X-Hidden-Fields";

    protected ContentApiController(IContentOperations content)
    {
        Operations = content ?? throw new ArgumentNullException(nameof(content));
    }

    protected IContentOperations Operations { get; }

    protected ContentOperationCaller Caller(string? culture = null, string? segment = null) => new(User, culture, segment);

    /// <summary>The operation's value, mapped by <paramref name="map"/> when given, or its problem.</summary>
    protected IActionResult Answer<T>(ContentOperationResult<T> result, Func<T, object?>? map = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Error is { } error)
            return Failure(error);
        if (result.VersionNumber is { } version)
            Response.Headers.ETag = ContentApiETag.Of(version);
        if (result.HiddenFields.Count > 0)
            Response.Headers[HiddenFieldsHeader] = string.Join(", ", result.HiddenFields);
        return Json(map == null ? result.Value : map(result.Value!));
    }

    /// <summary>
    /// What a write that saved the item <paramref name="id"/> answers: the item and the version number the write left it at. That
    /// is read again only for a type whose writes report none: by then it could be somebody else's.
    /// </summary>
    protected async Task<IActionResult> SavedAsync<T>(
        ContentOperationResult<T> result, ContentOperationCaller caller, string type, Guid? id, CancellationToken ct,
        int status = StatusCodes.Status200OK)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(caller);
        if (result.Error is { } error)
            return Failure(error);
        var version = result.VersionNumber ?? (id is { } known ? await Operations.GetVersionNumberAsync(caller, type, known, ct) : null);
        if (version is { } number)
            Response.Headers.ETag = ContentApiETag.Of(number);
        if (status == StatusCodes.Status201Created && id != null)
            Response.Headers.Location = LocationOf(type, id, caller);
        return Json(new SavedContent(id, version), status);
    }

    /// <summary>
    /// The version a write expects: <c>If-Match</c>, else <paramref name="fromBody"/>. A header that is not a tag of this API, or
    /// that contradicts the body, is a problem.
    /// </summary>
    protected IActionResult? ReadExpectedVersion(int? fromBody, out int? expected)
    {
        if (!ContentApiETag.TryRead(Request.Headers.IfMatch, out expected))
            return ContentApiProblems.Result(StatusCodes.Status400BadRequest, ContentApiETag.InvalidIfMatch);
        if (expected != null && fromBody != null && expected != fromBody)
            return ContentApiProblems.Result(StatusCodes.Status400BadRequest, "If-Match and expectedVersionNumber name different versions.");
        expected ??= fromBody;
        return null;
    }

    protected IActionResult Failure(ContentOperationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var type = RouteData.Values["childType"] ?? RouteData.Values["type"];
        return ContentApiProblems.Result(
            ContentApiProblems.StatusOf(error.Kind, !StringValues.IsNullOrEmpty(Request.Headers.IfMatch)),
            error.Message.Replace(ContentFieldMerger.FieldsHint, $"GET {BasePath}/types/{type} lists the fields.", StringComparison.Ordinal),
            error.Field);
    }

    private static JsonResult Json(object? value, int status = StatusCodes.Status200OK)
        => new(value, ContentApiJson.Options) { StatusCode = status };

    /// <summary>The path of the item in the caller's variant, never with a host name: the client chose the one it called.</summary>
    private string LocationOf(string type, Guid? id, ContentOperationCaller caller)
        => Request.PathBase.Add($"{BasePath}/items/{type}/{id}").ToUriComponent()
           + QueryString.Create(new Dictionary<string, string?> { ["culture"] = caller.Culture, ["segment"] = caller.Segment }
               .Where(p => !string.IsNullOrEmpty(p.Value)));
}
