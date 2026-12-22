using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Hooks;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Services.Permissions;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Services.ContentWriting;

/// <summary>
/// The services every <see cref="ContentWriteHandler{TDto}"/> needs, injected as one parameter (scoped), so a new one
/// never changes a content type's constructor again.
/// </summary>
public sealed class ContentWriteServices
{
    /// <param name="lifecycle">The content lifecycle gate; null (unit tests) runs every action ungated.</param>
    /// <param name="variantScope">The ambient write variant; null (unit tests) is the default variant.</param>
    /// <param name="relations">The relation queries the invariant-write guard compares against; null skips that check.</param>
    /// <param name="invariants">Which DTO members the default variant owns; null means none.</param>
    /// <param name="sites">The current site (its enabled cultures, for the per-culture slug check); null means none.</param>
    /// <param name="hooks">The publish rules and version-deletion hooks of the installed features; null means none.</param>
    /// <param name="fields">Refuses changes to fields the actor may not edit; null (unit tests) checks no field.</param>
    /// <param name="fieldAccess">Keeps the stored values of the component settings the actor may not view (never sent to
    /// them) in what they save; null (unit tests) keeps none.</param>
    public ContentWriteServices(
        IChangeSetScope changeSetScope,
        IRelationBinder relationBinder,
        IContentDeleteService deletes,
        IContentLifecycle? lifecycle = null,
        IContentVariantScope? variantScope = null,
        IContentRelations? relations = null,
        InvariantFieldMap? invariants = null,
        ISiteContext? sites = null,
        ContentStoreHooks? hooks = null,
        IContentFieldGuard? fields = null,
        IContentFieldAccess? fieldAccess = null)
    {
        ChangeSetScope = changeSetScope ?? throw new ArgumentNullException(nameof(changeSetScope));
        RelationBinder = relationBinder ?? throw new ArgumentNullException(nameof(relationBinder));
        Deletes = deletes ?? throw new ArgumentNullException(nameof(deletes));
        Lifecycle = lifecycle ?? PassThroughContentLifecycle.Instance;
        VariantScope = variantScope ?? new ContentVariantScope();
        Relations = relations;
        Invariants = invariants ?? InvariantFieldMap.Empty;
        Sites = sites;
        Hooks = hooks ?? ContentStoreHooks.None;
        Fields = fields;
        FieldAccess = fieldAccess;
    }

    /// <summary>Ambient change-set scoping.</summary>
    public IChangeSetScope ChangeSetScope { get; }

    /// <summary>Save-time validation of <c>[ContentRelation]</c> properties.</summary>
    public IRelationBinder RelationBinder { get; }

    /// <summary>The relation engine's delete cascade.</summary>
    public IContentDeleteService Deletes { get; }

    /// <summary>The content lifecycle gate every write action runs through.</summary>
    public IContentLifecycle Lifecycle { get; }

    /// <summary>The variant writes in this flow belong to (the default variant when no admin variant is open).</summary>
    public IContentVariantScope VariantScope { get; }

    /// <summary>Cross-type relation queries; null in a unit test that does not exercise the invariant-write guard.</summary>
    public IContentRelations? Relations { get; }

    /// <summary>Which content DTO members the default variant owns (the read overlay and the write guard).</summary>
    public InvariantFieldMap Invariants { get; }

    /// <summary>The current site; null in a unit test (then only the default culture's slugs are checked).</summary>
    public ISiteContext? Sites { get; }

    /// <summary>The installed features' publish rules and version-deletion hooks.</summary>
    public ContentStoreHooks Hooks { get; }

    /// <summary>The field rules' check on a save or restore; null in a unit test that does not exercise it.</summary>
    public IContentFieldGuard? Fields { get; }

    /// <summary>The actor's access to a form's fields and its component's settings.</summary>
    public IContentFieldAccess? FieldAccess { get; }
}
