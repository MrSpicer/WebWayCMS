namespace WebWayCMS.Data.Services.Settings;

/// <summary>
/// The stored settings could not be read and none are known from before. The host's configuration is no substitute: a
/// tenant's setting may be the stricter one (registration turned off, a tighter CSP).
/// </summary>
public sealed class SiteSettingsUnavailableException(Exception inner)
    : Exception("The settings of this site can't be read from the database.", inner);
