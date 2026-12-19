namespace WebWayCMS.Forms.Localization;

/// <summary>
/// The texts a module's scripts show through <c>WebWayText</c>. The admin and Identity layouts translate every
/// registered one into <c>&lt;html data-cms-text&gt;</c> (<see cref="CmsScriptText"/>).
/// </summary>
public sealed record CmsScriptTexts(IReadOnlyList<string> Keys);
