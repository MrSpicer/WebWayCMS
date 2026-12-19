namespace WebWayCMS;

/// <summary>The kinds of host a module or a startup step applies to.</summary>
[Flags]
public enum CmsHostKinds
{
    /// <summary>A rendering-only host (<c>AddWebWayCmsRendering</c>).</summary>
    Rendering = 1,

    /// <summary>An admin host (<c>AddWebWayCms</c> / <c>AddWebWayCmsAdmin</c>).</summary>
    Admin = 2,

    /// <summary>Every host.</summary>
    All = Rendering | Admin,
}
