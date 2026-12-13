namespace WebWayCMS.Data.Services.Variants;

/// <summary>
/// A relation of a content type whose rows are owned by the default variant even though it is not a containment
/// (for example a page's <c>config.PageLayoutNodeId</c>): a translation reads the default version's rows and keeps
/// them on save. Registered as a singleton; <see cref="InvariantFieldMap"/> collects them.
/// </summary>
/// <param name="ContentType">The content DTO type (an <see cref="IVersionedContent"/>).</param>
/// <param name="RelationName">The relation row name, as stored (a configuration relation includes its <c>config.</c> prefix).</param>
public sealed record InvariantRelation(Type ContentType, string RelationName);
