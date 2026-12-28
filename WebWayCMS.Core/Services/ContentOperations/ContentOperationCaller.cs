using System.Security.Claims;

namespace WebWayCMS.Services.ContentOperations;

/// <summary>Who asks for a content operation, and in which variant.</summary>
/// <param name="User">The calling user; null (every check then refuses) when there is none.</param>
/// <param name="Culture">The variant culture (a BCP 47 tag the site has enabled); the site's default culture when null or empty.</param>
/// <param name="Segment">The variant segment; the default segment when null or empty.</param>
public sealed record ContentOperationCaller(ClaimsPrincipal? User, string? Culture = null, string? Segment = null);
