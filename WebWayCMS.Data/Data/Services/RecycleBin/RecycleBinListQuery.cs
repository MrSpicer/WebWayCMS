using System.Linq.Expressions;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Data.Services.RecycleBin;

/// <summary>A page of the recycle bin, newest first.</summary>
/// <param name="ContentType">Only entries of this content type; null for all.</param>
public sealed record RecycleBinListQuery(string? ContentType = null, int Skip = 0, int Take = 50)
{
    /// <summary>
    /// The entries whose item's default current draft matches this are listed (with <see cref="CreatedBy"/>'s); null lists
    /// every entry.
    /// </summary>
    public Expression<Func<ContentVersion, bool>>? Visible { get; init; }

    /// <summary>With <see cref="Visible"/>: the entries whose every content item this user created are listed too.</summary>
    public Guid? CreatedBy { get; init; }
}
