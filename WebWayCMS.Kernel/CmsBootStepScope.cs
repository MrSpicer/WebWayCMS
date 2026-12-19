namespace WebWayCMS;

/// <summary>Which site a startup step works in (<see cref="IWebWayCmsBuilder.AddBootStep"/>).</summary>
public enum CmsBootStepScope
{
    /// <summary>The step runs once for every site, reading and writing that site's content.</summary>
    EachSite,

    /// <summary>The step runs once and belongs to no site (roles, tokens): it finds no site content and can create none.</summary>
    NoSite,
}
