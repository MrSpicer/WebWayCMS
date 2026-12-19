namespace WebWayCMS.Services.ContentSeeding;

/// <summary>A tenant a seed document declares, with its connection-string configuration key (not the secret).</summary>
public sealed record DeclaredTenant(Guid Id, string? Name, string? ConnectionStringReference, string Source);
