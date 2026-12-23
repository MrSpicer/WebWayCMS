namespace WebWayCMS.Consent.Models;

/// <summary>What the banner view needs: the site's policy version and the JSON cookie configuration.</summary>
public sealed record ConsentBannerViewModel(string Version, string ConfigJson);
