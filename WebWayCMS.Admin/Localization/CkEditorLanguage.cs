namespace WebWayCMS.Presentation.Localization;

/// <summary>
/// The rich-text editor's interface language for an admin UI culture: the pinned CKEditor release's translation
/// file (<c>translations/{code}.umd.js</c>, under <c>CspPolicyBuilder.CkEditorScriptSource</c>) and its Subresource
/// Integrity hash. English loads nothing. A regional tag uses its language's file (<c>fr-CA</c> → <c>fr</c>) and
/// Simplified Chinese is CKEditor's <c>zh-cn</c>. A CKEditor upgrade needs new hashes here too.
/// </summary>
public sealed record CkEditorLanguage(string Code, string Integrity)
{
    /// <summary>The CDN folder of the pinned release (the same as <c>CspPolicyBuilder.CkEditorScriptSource</c>).</summary>
    public const string ReleaseBase = "https://cdn.ckeditor.com/ckeditor5/46.1.1/";

    private static readonly IReadOnlyDictionary<string, string> Integrities = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["fr"] = "sha384-+UVY/MN3/wS5rvzzvDKqf/ysOo9CTPv2VE+xiByvc8uyBOuSWx4mUY4SjFRXgsFL",
        ["es"] = "sha384-BPT3Q1ofPnMH5Mg6mDAfOKMWi1p2SLeTxxcas6Uxfoe2jG0YCzRw0/8MzhRQdqvL",
        ["zh-cn"] = "sha384-pBuxQdBqdyogZmQmD4lrfav884cmwLtcnu2jJ9KDGrd/xF2u9AJCoVoEmhijaxt4",
    };

    /// <summary>The translation file's URL.</summary>
    public string Url => ReleaseBase + "translations/" + Code + ".umd.js";

    /// <summary>The language for <paramref name="uiCulture"/>, or <see langword="null"/> for English (or a language
    /// CKEditor's pinned translations are not shipped for).</summary>
    public static CkEditorLanguage? For(string? uiCulture)
    {
        if (string.IsNullOrEmpty(uiCulture))
            return null;

        var tag = uiCulture.ToLowerInvariant();
        var code = tag.StartsWith("zh", StringComparison.Ordinal)
            ? (tag is "zh-hant" or "zh-tw" or "zh-hk" or "zh-mo" || tag.StartsWith("zh-hant-", StringComparison.Ordinal) ? null : "zh-cn")
            : tag.Split('-')[0];
        return code is not null && Integrities.TryGetValue(code, out var integrity) ? new CkEditorLanguage(code, integrity) : null;
    }
}
