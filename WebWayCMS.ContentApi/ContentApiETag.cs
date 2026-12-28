using System.Globalization;

using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace WebWayCMS.ContentApi;

/// <summary>An item's entity tag: the version number of its current draft in the selected variant.</summary>
internal static class ContentApiETag
{
    public const string InvalidIfMatch = "If-Match must be the ETag of one earlier answer for this item, such as \"7\".";

    public static string Of(int versionNumber) => $"\"{versionNumber.ToString(CultureInfo.InvariantCulture)}\"";

    /// <summary>
    /// The version an <c>If-Match</c> header names; null without the header or for <c>*</c> (any version). False when it is not
    /// one of the API's tags. A weak tag counts too: a compressing proxy weakens them, and the number is exact all the same.
    /// </summary>
    public static bool TryRead(StringValues header, out int? versionNumber)
    {
        versionNumber = null;
        if (StringValues.IsNullOrEmpty(header))
            return true;
        if (!EntityTagHeaderValue.TryParseList(header, out var tags) || tags is not [var tag])
            return false;
        if (tag.Equals(EntityTagHeaderValue.Any))
            return true;
        if (!int.TryParse(tag.Tag.AsSpan().Trim('"'), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return false;
        versionNumber = number;
        return true;
    }
}
