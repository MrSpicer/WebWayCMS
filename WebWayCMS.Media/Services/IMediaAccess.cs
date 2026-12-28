namespace WebWayCMS.Data.Services;

/// <summary>
/// Decides who is served a media file: a file no image item uses (an orphan, a rich-text embed) is public; one that images
/// use is served when the visitor may view at least one of them (their current draft or published version).
/// </summary>
public interface IMediaAccess
{
    /// <summary>The current visitor's access to the file <paramref name="hash"/>.</summary>
    Task<MediaAccessLevel> CheckAsync(string hash, CancellationToken ct = default);

    /// <summary>
    /// The files of <paramref name="hashes"/> the current user is not served (<see cref="MediaAccessLevel.Refused"/>), decided
    /// together, so a list can leave them out.
    /// </summary>
    Task<IReadOnlySet<string>> RefusedAsync(IReadOnlyCollection<string> hashes, CancellationToken ct = default);
}
