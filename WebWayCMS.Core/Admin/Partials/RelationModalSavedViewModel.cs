namespace WebWayCMS.Admin.Partials;

/// <summary>
/// The page a successful save inside the reference picker's modal renders: <c>relation-modal.js</c> reads the
/// saved item's node id and title from it and hands them to the source form's picker.
/// </summary>
public sealed record RelationModalSavedViewModel(Guid? Id, string Title);
