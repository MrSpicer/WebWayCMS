using WebWayCMS.Data.Models;

namespace WebWayCMS.Models.Shared;

public sealed class VersionItemViewModel
{
    public Guid Id { get; init; }
    public int Version { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? AuthorName { get; set; }
    public Guid? CreatedBy { get; init; }
    public string? ChangeNote { get; init; }
    public ContentVersionState State { get; init; }
    public Guid ChangeSetId { get; init; }
    public DateTime CreationDate { get; init; }
    public DateTime ModificationDate { get; init; }
    public bool IsPublished { get; init; }
    public bool IsDeleted { get; init; }
    /// <summary>True for the newest version of the row's own item (in the variant the history is restricted to).</summary>
    public bool IsLatest { get; set; }

    /// <summary>True for the current draft of the row's own item, in the row's own variant.</summary>
    public bool IsCurrentDraft { get; init; }

    /// <summary>The version's culture (the site's default culture is empty).</summary>
    public string Culture { get; init; } = string.Empty;

    /// <summary>The version's segment (the default segment is empty).</summary>
    public string Segment { get; init; } = string.Empty;

    /// <summary>The item the version belongs to (a combined history mixes several).</summary>
    public Guid NodeId { get; init; }

    /// <summary>The item's label in a combined history.</summary>
    public string? WidgetLabel { get; init; }

    /// <summary>The row's item's current draft version number (its restore's expected version), when known.</summary>
    public int? NodeCurrentVersionNumber { get; init; }

    /// <summary>
    /// The history row for <paramref name="version"/>; <paramref name="maxVersion"/> is the newest version number
    /// of the same item. A combined history also names the row's widget and its current version.
    /// </summary>
    public static VersionItemViewModel From(
        IVersionedContent version, int maxVersion, string title, string? widgetLabel = null, int? nodeCurrentVersionNumber = null)
    {
        ArgumentNullException.ThrowIfNull(version);
        var v = version.Version;
        return new VersionItemViewModel
        {
            Id = version.VersionId,
            Version = v.VersionNumber,
            Title = title,
            CreationDate = v.Node.CreatedUtc,
            ModificationDate = v.CreatedUtc,
            IsPublished = v.State == ContentVersionState.Published,
            IsDeleted = v.Node.IsDeleted,
            IsLatest = v.VersionNumber == maxVersion,
            IsCurrentDraft = v.IsCurrentDraft,
            CreatedBy = v.CreatedBy,
            ChangeNote = v.ChangeNote,
            State = v.State,
            ChangeSetId = v.ChangeSetId,
            Culture = v.Culture,
            Segment = v.Segment,
            NodeId = v.Node.Id,
            WidgetLabel = widgetLabel,
            NodeCurrentVersionNumber = nodeCurrentVersionNumber,
        };
    }
}
