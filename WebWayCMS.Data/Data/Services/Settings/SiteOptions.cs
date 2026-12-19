namespace WebWayCMS.Data.Services.Settings;

/// <inheritdoc cref="ISiteOptions{TOptions}"/>
public sealed class SiteOptions<TOptions> : ISiteOptions<TOptions> where TOptions : class, new()
{
    private readonly ISiteSettings _settings;
    private readonly string _sectionName;

    public SiteOptions(ISiteSettings settings, string sectionName)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _sectionName = string.IsNullOrWhiteSpace(sectionName)
            ? throw new ArgumentException("A section name is required.", nameof(sectionName))
            : sectionName;
    }

    public TOptions Value => _settings.Bind<TOptions>(_sectionName);
}
