using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Lifecycle;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Models.Shared;

/// <summary>
/// The services every <see cref="AdminCrudModel{TDto}"/> needs, injected as one parameter (scoped), so a new one
/// never changes a content type's constructor again.
/// </summary>
public sealed class AdminCrudServices
{
    /// <param name="lifecycle">The content lifecycle gate; null (unit tests) runs every action ungated.</param>
    public AdminCrudServices(
        IChangeSetScope changeSetScope,
        IRelationBinder relationBinder,
        IContentDeleteService deletes,
        IContentLifecycle? lifecycle = null)
    {
        ChangeSetScope = changeSetScope ?? throw new ArgumentNullException(nameof(changeSetScope));
        RelationBinder = relationBinder ?? throw new ArgumentNullException(nameof(relationBinder));
        Deletes = deletes ?? throw new ArgumentNullException(nameof(deletes));
        Lifecycle = lifecycle ?? PassThroughContentLifecycle.Instance;
    }

    /// <summary>Ambient change-set scoping.</summary>
    public IChangeSetScope ChangeSetScope { get; }

    /// <summary>Save-time validation of <c>[ContentRelation]</c> properties.</summary>
    public IRelationBinder RelationBinder { get; }

    /// <summary>The relation engine's delete cascade.</summary>
    public IContentDeleteService Deletes { get; }

    /// <summary>The content lifecycle gate every write action runs through.</summary>
    public IContentLifecycle Lifecycle { get; }
}
