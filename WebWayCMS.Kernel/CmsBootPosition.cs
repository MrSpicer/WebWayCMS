namespace WebWayCMS;

/// <summary>
/// Where in the startup sequence a module's boot step runs. The database is migrated and the default site exists
/// before the first position. Steps at one position run in registration order, which is dependency order for modules.
/// </summary>
public enum CmsBootPosition
{
    /// <summary>Before the code-declared registrations (content types, widgets, form components, page types, routes) are synced.</summary>
    BeforeRegistrations,

    /// <summary>After the registrations are synced, before the content seed is applied.</summary>
    BeforeContent,

    /// <summary>After the content seed was applied, before the host serves its first request.</summary>
    AfterContent,
}
