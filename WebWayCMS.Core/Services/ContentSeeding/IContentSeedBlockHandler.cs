namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// Applies one kind of top-level block of the content seed documents (for example <c>"permissions": […]</c>), so a module
/// can seed what is not a content item through the same files. The seeder calls it once per site, after that site's items,
/// with the blocks of the documents that apply to the site (in file order), as the system. A block's references to seeded
/// items (<c>@seed:{id}</c>) resolve through the site's ledger (<c>IContentSeedRecordService</c>), which also records what
/// was applied.
/// </summary>
public interface IContentSeedBlockHandler
{
    /// <summary>The top-level property the handler applies (compared case-insensitively), e.g. <c>permissions</c>.</summary>
    string Block { get; }

    Task ApplyAsync(IReadOnlyList<ContentSeedBlock> blocks, CancellationToken ct = default);
}
