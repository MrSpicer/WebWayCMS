using Microsoft.AspNetCore.Http;

using WebWayCMS.Data.Services;
using WebWayCMS.Services.ContentWriting;

namespace WebWayCMS.Controllers.Admin.Handlers;

/// <summary>
/// The admin side of one content type: what <see cref="IContentWriteHandler"/> does, plus the lists, views, pickers
/// and roles of its admin screens. Registered as IAdminCrudHandler and resolved by IAdminHandlerRegistry via
/// ContentType. Its writes are the write handler's (see <see cref="Models.Shared.AdminCrudModel{TDto}"/>).
/// </summary>
public interface IAdminCrudHandler : IContentWriteHandler
{
    /// <summary>
    /// Whether this screen has no translations: registries, CMS routes and the single-zone editor. Such screens stay
    /// in the default variant and show no language UI, whatever culture or segment the admin selected.
    /// </summary>
    bool IsCultureNeutral => false;

    /// <summary>
    /// Roles allowed for write operations (Edit POST, Delete).
    /// null = Admin only. Provide ["Admin","Editor"] to also allow editors.
    /// </summary>
    string[]? WriteRoles { get; }

    /// <summary>Whether this content type can be previewed (renders its current draft).</summary>
    bool SupportsPreview => false;

    /// <summary>Roles allowed to publish/unpublish. Defaults to <see cref="WriteRoles"/>.</summary>
    string[]? PublishRoles => WriteRoles;

    /// <summary>Absolute Razor view path, e.g. "~/Views/AdminContentBlock/ContentBlocks.cshtml".</summary>
    string IndexViewPath { get; }

    /// <summary>Absolute Razor view path for the create/edit form.</summary>
    string UpsertViewPath { get; }

    Task<object> GetIndexViewModelAsync(CancellationToken ct = default);

    /// <summary>
    /// Returns the index view model, allowing handlers to filter based on query parameters.
    /// Default implementation falls through to the parameterless overload.
    /// </summary>
    Task<object> GetIndexViewModelAsync(IQueryCollection query, CancellationToken ct = default)
        => GetIndexViewModelAsync(ct);

    /// <summary>Returns [ { id, title } ] for entity picker dropdowns.</summary>
    Task<IEnumerable<object>> GetApiListAsync(CancellationToken ct = default);

    /// <summary>
    /// One page of <see cref="GetApiListAsync(CancellationToken)"/> with the total (MCP <c>list_content</c>);
    /// <paramref name="skip"/>/<paramref name="take"/> are normalized by <see cref="ContentPaging.Normalize"/>. By
    /// default the whole list is read and paged in memory; a handler over a content store pages in the database.
    /// </summary>
    async Task<ContentPage<object>> GetApiListPageAsync(int skip, int take, CancellationToken ct = default)
        => ContentPage<object>.From(await GetApiListAsync(ct), skip, take);

    /// <summary>
    /// The list for a containment picker on the form of node <paramref name="excludeSubtreeOf"/>: that
    /// node and its containment descendants can't contain it, so a handler may leave them out. By
    /// default it is the plain <see cref="GetApiListAsync(CancellationToken)"/> list (the relation binder
    /// still refuses such a pick on save).
    /// </summary>
    Task<IEnumerable<object>> GetApiListExcludingSubtreeAsync(Guid excludeSubtreeOf, CancellationToken ct = default)
        => GetApiListAsync(ct);

    /// <summary>Whether this handler exposes additional named API lists (e.g. "articlelists").</summary>
    bool HasSecondaryApiList { get; }

    /// <summary>The names of the additional API lists exposed by <see cref="GetSecondaryApiListAsync"/>.</summary>
    IReadOnlyList<string> SecondaryApiListKeys => [];

    /// <summary>Returns a secondary named list, keyed by an arbitrary string.</summary>
    Task<IEnumerable<object>> GetSecondaryApiListAsync(string key, CancellationToken ct = default);

    /// <summary>Optional: exposes GET /wadmin/{contentType}/registry endpoints.</summary>
    IAdminRegistryHandler? RegistryHandler { get; }
}
