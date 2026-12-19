namespace WebWayCMS.Data.Models;

/// <summary>A tenant- or site-level configuration override. Values marked <see cref="IsSecret"/> are protected with
/// Data Protection and never returned by MCP.</summary>
public record SiteSettingDTO
{
    public Guid Id { get; set; }

    public SiteSettingScope Scope { get; set; }

    /// <summary>The tenant id or site id the override belongs to, by <see cref="Scope"/>.</summary>
    public Guid ScopeId { get; set; }

    /// <summary>A configuration path such as <c>Smtp:Host</c>.</summary>
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public bool IsSecret { get; set; }
}
