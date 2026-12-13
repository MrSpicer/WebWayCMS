namespace WebWayCMS.Data.Services;

/// <summary>The page-size rules shared by every paged content list (admin list screens, MCP <c>list_content</c>).</summary>
public static class ContentPaging
{
    /// <summary>The page size when none (or a non-positive one) is asked for.</summary>
    public const int DefaultTake = 50;

    /// <summary>The largest page size served.</summary>
    public const int MaxTake = 200;

    /// <summary><paramref name="skip"/> at least 0, <paramref name="take"/> in 1..<see cref="MaxTake"/> (<see cref="DefaultTake"/> when not positive).</summary>
    public static (int Skip, int Take) Normalize(int skip, int take)
        => (Math.Max(0, skip), take <= 0 ? DefaultTake : Math.Min(take, MaxTake));
}
