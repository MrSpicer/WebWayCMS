namespace WebWayCMS.Data.Services.Redaction;

/// <summary>The outcome of a personal-data redaction action.</summary>
public sealed record ContentRedactionResult(bool Success, string? ErrorMessage, int VersionsChanged, int OccurrencesReplaced)
{
    public static ContentRedactionResult Ok(int versionsChanged, int occurrences) => new(true, null, versionsChanged, occurrences);

    public static ContentRedactionResult Fail(string errorMessage) => new(false, errorMessage, 0, 0);
}
