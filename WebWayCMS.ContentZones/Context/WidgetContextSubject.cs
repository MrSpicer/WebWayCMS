namespace WebWayCMS.ContentZones;

/// <summary>
/// A content item an ancestor renders, which a descendant widget can inherit (itself, or one of its relations).
/// </summary>
/// <param name="NodeId">The content node.</param>
/// <param name="ContentType">
/// Its content type key (or singular), as a relation declares it; matched like the relation binder does. Null for a
/// subject inferred from the model a widget rendered: the resolver looks its type up when it needs it.
/// </param>
/// <param name="SourceField">
/// The configuration property it came from, or null when the widget provided it at runtime
/// (<c>WidgetViewComponent.ProvideSubject</c>, e.g. the item a URL slug selected).
/// </param>
public sealed record WidgetContextSubject(Guid NodeId, string? ContentType, string? SourceField = null);
