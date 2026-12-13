using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Variants;

namespace WebWayCMS.Data.Services;

/// <summary>
/// The admin-side version filters (a variant's current drafts and published versions), in one place, so a query
/// can't drop a condition another copy kept. Read-context selection (what a visitor sees) stays in
/// <see cref="ContentQueryExtensions.AtReadContext{T}"/>. The parameterless overloads are the default variant, so
/// existing callers are unchanged. Each overload pair covers a content type's rows and the
/// <see cref="ContentVersion"/> rows themselves.
/// </summary>
public static class VersionQueryExtensions
{
    /// <summary>Versions in one variant.</summary>
    public static IQueryable<T> InVariant<T>(this IQueryable<T> q, ContentVariant variant) where T : class, IVersionedContent
        => q.Where(e => e.Version.Culture == variant.Culture && e.Version.Segment == variant.Segment);

    /// <inheritdoc cref="InVariant{T}(IQueryable{T}, ContentVariant)"/>
    public static IQueryable<ContentVersion> InVariant(this IQueryable<ContentVersion> q, ContentVariant variant)
        => q.Where(v => v.Culture == variant.Culture && v.Segment == variant.Segment);

    /// <summary>Versions of the default variant (empty culture and segment).</summary>
    public static IQueryable<T> DefaultVariant<T>(this IQueryable<T> q) where T : class, IVersionedContent
        => q.InVariant(ContentVariant.Default);

    /// <inheritdoc cref="DefaultVariant{T}(IQueryable{T})"/>
    public static IQueryable<ContentVersion> DefaultVariant(this IQueryable<ContentVersion> q)
        => q.InVariant(ContentVariant.Default);

    /// <summary>A variant's current draft of every node that is not deleted.</summary>
    public static IQueryable<T> CurrentDrafts<T>(this IQueryable<T> q, ContentVariant variant) where T : class, IVersionedContent
        => q.InVariant(variant).Where(e => e.Version.IsCurrentDraft && !e.Version.Node.IsDeleted);

    /// <inheritdoc cref="CurrentDrafts{T}(IQueryable{T}, ContentVariant)"/>
    public static IQueryable<ContentVersion> CurrentDrafts(this IQueryable<ContentVersion> q, ContentVariant variant)
        => q.InVariant(variant).Where(v => v.IsCurrentDraft && !v.Node.IsDeleted);

    /// <summary>The default variant's current draft of every node that is not deleted.</summary>
    public static IQueryable<T> CurrentDrafts<T>(this IQueryable<T> q) where T : class, IVersionedContent
        => q.CurrentDrafts(ContentVariant.Default);

    /// <inheritdoc cref="CurrentDrafts{T}(IQueryable{T})"/>
    public static IQueryable<ContentVersion> CurrentDrafts(this IQueryable<ContentVersion> q)
        => q.CurrentDrafts(ContentVariant.Default);

    /// <summary>A variant's published version of every node that is not deleted.</summary>
    public static IQueryable<T> Published<T>(this IQueryable<T> q, ContentVariant variant) where T : class, IVersionedContent
        => q.InVariant(variant).Where(e => e.Version.State == ContentVersionState.Published && !e.Version.Node.IsDeleted);

    /// <summary>The default variant's published version of every node that is not deleted.</summary>
    public static IQueryable<T> Published<T>(this IQueryable<T> q) where T : class, IVersionedContent
        => q.Published(ContentVariant.Default);
}
