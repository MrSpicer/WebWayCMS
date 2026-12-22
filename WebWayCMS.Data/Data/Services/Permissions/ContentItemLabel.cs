namespace WebWayCMS.Data.Services.Permissions;

/// <summary>What names an item on a screen: its content type and the title of its current draft.</summary>
public sealed record ContentItemLabel(string ContentType, string Title);
