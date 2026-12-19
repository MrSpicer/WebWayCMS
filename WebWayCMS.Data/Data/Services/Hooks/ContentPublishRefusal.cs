namespace WebWayCMS.Data.Services.Hooks;

/// <summary>An <see cref="IContentPublishRule"/>'s answer when a version can't go live now.</summary>
/// <param name="Message">Shown to the user.</param>
/// <param name="IsDeferred">
/// The version goes live later without another publish. A content type's publish reports that as a success carrying
/// the message; the store itself still refuses, because nothing went live.
/// </param>
public sealed record ContentPublishRefusal(string Message, bool IsDeferred = false);
