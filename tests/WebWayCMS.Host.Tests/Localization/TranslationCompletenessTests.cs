using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using NUnit.Framework;

using WebWayCMS.Accounts.Localization;
using WebWayCMS.Admin.Localization;
using WebWayCMS.EditingAwareness.Localization;
using WebWayCMS.Mcp.Localization;
using WebWayCMS.Media.Localization;

namespace WebWayCMS.Host.Tests.Localization;

/// <summary>
/// Every admin text has a translation in all three shipped languages, with the same placeholders: the views'
/// <c>Localizer</c> keys (in their own package's resource), the <c>[FormProperty]</c> texts and the messages the code
/// shows (flashes, model errors, JSON errors, message constants, <c>(false, "…")</c> results; in any package's
/// resource, an interpolated message as its <c>{0}</c> template), and the scripts' <c>WebWayText</c> keys, which must
/// also be listed in their package's <c>*ScriptTexts</c>. Reads the sources, so it
/// runs from a checkout.
/// </summary>
[TestFixture]
public class TranslationCompletenessTests
{
    private static readonly string[] Cultures = ["fr", "es", "zh-Hans"];

    private const string Literal = @"""((?:[^""\\]|\\.)*)""";

    private static readonly Regex ViewKey = new(@"Localizer(?<kind>\[|\.GetString\()\s*" + Literal, RegexOptions.Compiled);
    private static readonly Regex FormProperty = new(
        @"\[FormProperty(?:\((?<args>(?:[^()""]|""(?:[^""\\]|\\.)*""|\((?:[^()""]|""(?:[^""\\]|\\.)*"")*\))*)\))?\](?<between>(?:\s*\[[^\]]*\])*)\s*public\s+[\w<>?,.\[\] ]+?\s+(?<name>\w+)\s*\{",
        RegexOptions.Compiled);
    private static readonly Regex FormText = new(@"\b(Label|HelpText|Placeholder|Group|PatternErrorMessage|DropdownOptions)\s*=\s*" + Literal, RegexOptions.Compiled);
    private static readonly Regex Message = new(
        @"(?:\bFlash(?:Success|Error)?\(\s*(?:[^,()]+,\s*)?|AddModelError\([^,]+,\s*|\berror\s*=\s*|const\s+string\s+\w*Message\s*=\s*|\(\s*false\s*,\s*)(?<interp>\$?)""",
        RegexOptions.Compiled);
    private static readonly Regex ScriptKey = new(
        @"(?:\bT|WebWayText|\.text)\(\s*'((?:[^'\\]|\\.)*)'|fallbackError:\s*'((?:[^'\\]|\\.)*)'", RegexOptions.Compiled);
    private static readonly Regex Placeholder = new(@"(?<!\{)\{(\d)\}(?!\})", RegexOptions.Compiled);

    private static string Root
    {
        get
        {
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "WebWayCMS.sln")))
                dir = dir.Parent;
            return dir?.FullName ?? throw new InvalidOperationException("The repository root (WebWayCMS.sln) was not found.");
        }
    }

    /// <summary>Package directory name → culture → key → value.</summary>
    private static Dictionary<string, Dictionary<string, Dictionary<string, string>>> LoadResources()
    {
        var result = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>(StringComparer.Ordinal);
        foreach (var neutral in NeutralResourceFiles())
        {
            var package = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(neutral))!);
            var perCulture = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            foreach (var culture in Cultures)
            {
                var file = neutral[..^".resx".Length] + "." + culture + ".resx";
                // Keys ignore case, as the resource lookup does (two keys differing only in case fail their own test).
                perCulture[culture] = File.Exists(file)
                    ? ResourceNames(file).GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            result[package] = perCulture;
        }

        return result;
    }

    private static IEnumerable<string> NeutralResourceFiles()
        => Directory.GetFiles(Root, "*Resources.resx", SearchOption.AllDirectories)
            .Where(p => p.Contains($"{Path.DirectorySeparatorChar}Resources{Path.DirectorySeparatorChar}")
                        && !p.Contains("TestHost") && !p.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}")
                        && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    private static IEnumerable<(string Name, string Value)> ResourceNames(string file)
        => XDocument.Load(file).Root!.Elements("data")
            .Select(d => ((string)d.Attribute("name")!, (string?)d.Element("value") ?? string.Empty));

    private static IEnumerable<string> SourceFiles(string pattern) =>
        Directory.GetFiles(Root, pattern, SearchOption.AllDirectories)
            .Where(p =>
            {
                var relative = Path.GetRelativePath(Root, p);
                var top = relative.Split(Path.DirectorySeparatorChar)[0];
                return top.StartsWith("WebWayCMS", StringComparison.Ordinal) && top != "WebWayCMS.TestHost" && !IsMcpTool(relative)
                       && !relative.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                       && !relative.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                       && !relative.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}")
                       && !relative.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}")
                       && !relative.Contains($"wwwroot{Path.DirectorySeparatorChar}lib{Path.DirectorySeparatorChar}");
            });

    /// <summary>The MCP server's own code and each module's toolset, which speak English.</summary>
    private static bool IsMcpTool(string relative)
    {
        var parts = relative.Split(Path.DirectorySeparatorChar);
        return parts[0] == "WebWayCMS.Mcp.Tools" || (parts[0] == "WebWayCMS.Mcp" && parts.Length == 2) || (parts.Length > 2 && parts[1] == "Mcp");
    }

    private static string Unescape(string literal) => Regex.Unescape(literal.Replace(@"\""", "\""));

    private static bool InAll(Dictionary<string, Dictionary<string, string>> package, string key) =>
        Cultures.All(c => package[c].TryGetValue(key, out var value) && value.Length > 0);

    private static bool InAny(Dictionary<string, Dictionary<string, Dictionary<string, string>>> resources, string key) =>
        Cultures.All(c => resources.Values.Any(p => p[c].TryGetValue(key, out var value) && value.Length > 0));

    [Test]
    public void EveryPackage_HasTheSameKeysInEveryLanguage_WithMatchingPlaceholders()
    {
        var problems = new List<string>();
        foreach (var (package, perCulture) in LoadResources())
        {
            var keys = perCulture.Values.SelectMany(d => d.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var culture in Cultures)
            {
                problems.AddRange(keys.Where(k => !perCulture[culture].ContainsKey(k)).Select(k => $"{package} {culture}: missing '{k}'"));
                foreach (var (key, value) in perCulture[culture])
                {
                    var expected = Placeholders(key);
                    var actual = Placeholders(value);
                    if (!expected.SetEquals(actual))
                        problems.Add($"{package} {culture}: '{key}' has placeholders {{{string.Join(",", actual)}}}, expected {{{string.Join(",", expected)}}}");
                }
            }
        }

        Assert.That(problems, Is.Empty, string.Join(Environment.NewLine, problems));
    }

    [Test]
    public void NoResource_HasKeysDifferingOnlyInCase()
    {
        // The resource compiler keeps only one of them; the lookup ignores case, so one key serves both.
        var problems = NeutralResourceFiles()
            .SelectMany(neutral => Cultures.Select(c => neutral[..^".resx".Length] + "." + c + ".resx"))
            .Where(File.Exists)
            .SelectMany(file => ResourceNames(file).GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => $"{Path.GetFileName(file)}: {string.Join(", ", g.Select(d => $"'{d.Name}'"))}"))
            .ToList();

        Assert.That(problems, Is.Empty, string.Join(Environment.NewLine, problems));
    }

    [Test]
    public void EveryViewKey_IsTranslatedInItsPackage()
    {
        var resources = LoadResources();
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var view in SourceFiles("*.cshtml"))
        {
            var package = Path.GetRelativePath(Root, view).Split(Path.DirectorySeparatorChar)[0];
            foreach (Match match in ViewKey.Matches(File.ReadAllText(view)))
            {
                var key = Unescape(match.Groups[1].Value);
                // The indexer reads only the view's own package; GetString also falls back to every package.
                var ownOnly = match.Groups["kind"].Value == "[";
                var found = resources.TryGetValue(package, out var own)
                    ? InAll(own, key) || (!ownOnly && InAny(resources, key))
                    : InAny(resources, key);
                if (!found)
                    missing.Add($"{package}: '{key}' ({Path.GetFileName(view)})");
            }
        }

        Assert.That(missing, Is.Empty, string.Join(Environment.NewLine, missing));
    }

    [Test]
    public void EveryFormPropertyText_IsTranslated()
    {
        var resources = LoadResources();
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in SourceFiles("*.cs"))
        {
            foreach (Match property in FormProperty.Matches(File.ReadAllText(file)))
            {
                var texts = new List<string>();
                var args = property.Groups["args"].Value;
                // A hidden field shows no label.
                if (Regex.IsMatch(args, @"EditorType\.Hidden|FormComponent\s*=\s*""Hidden"""))
                    continue;

                // The label: Label = "…", the first positional argument, or (named by a constant) not inferred.
                var hasLabel = Regex.IsMatch(args, @"\bLabel\s*=");
                if (Regex.Match(args, @"^\s*" + Literal) is { Success: true } positional)
                {
                    texts.Add(Unescape(positional.Groups[1].Value));
                    hasLabel = true;
                }
                foreach (Match text in FormText.Matches(property.Groups["args"].Value))
                {
                    var value = Unescape(text.Groups[2].Value);
                    if (text.Groups[1].Value == "DropdownOptions")
                        texts.AddRange(value.Split(',').Where(o => o.Contains(':')).Select(o => o.Split(':', 2)[1]));
                    else
                        texts.Add(value);
                }

                if (!hasLabel)
                    texts.Add(Forms.FormPropertyBuilder.InsertSpaces(property.Groups["name"].Value));

                missing.UnionWith(texts.Where(t => t.Length > 0 && !InAny(resources, t)).Select(t => $"'{t}' ({Path.GetFileName(file)})"));
            }
        }

        Assert.That(missing, Is.Empty, string.Join(Environment.NewLine, missing));
    }

    [Test]
    public void EveryShownCodeMessage_IsTranslated()
    {
        var resources = LoadResources();
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in SourceFiles("*.cs"))
        {
            var source = File.ReadAllText(file);
            foreach (Match match in Message.Matches(source))
            {
                var message = ReadLiteral(source, match.Index + match.Length, match.Groups["interp"].Value == "$");
                if (message is null || !Regex.IsMatch(message, "[A-Za-z]{2,}"))
                    continue;
                if (!InAny(resources, message))
                    missing.Add($"'{message}' ({Path.GetFileName(file)})");
            }
        }

        Assert.That(missing, Is.Empty, string.Join(Environment.NewLine, missing));
    }

    [Test]
    public void EveryScriptText_IsListedAndTranslated()
    {
        var resources = LoadResources();
        var listed = new[] { AdminScriptTexts.Keys, AccountsScriptTexts.Keys, EditingScriptTexts.Keys, McpScriptTexts.Keys, MediaScriptTexts.Keys }
            .SelectMany(k => k).ToHashSet(StringComparer.Ordinal);
        var used = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var script in SourceFiles("*.js").Where(IsScriptSource))
        {
            foreach (Match match in ScriptKey.Matches(File.ReadAllText(script)))
                used.Add((match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value).Replace(@"\'", "'"));
        }

        Assert.Multiple(() =>
        {
            Assert.That(used.Where(k => !listed.Contains(k)), Is.Empty, "used in a script but not in a *ScriptTexts list: "
                + string.Join(" | ", used.Where(k => !listed.Contains(k))));
            Assert.That(listed.Where(k => !used.Contains(k)), Is.Empty, "listed but used by no script: "
                + string.Join(" | ", listed.Where(k => !used.Contains(k))));
            Assert.That(listed.Where(k => !InAny(resources, k)), Is.Empty, "not translated: "
                + string.Join(" | ", listed.Where(k => !InAny(resources, k))));
        });
    }

    /// <summary>A script someone edits: not a build-time copy (the zone editor's and the forms' wwwroot copies) nor a
    /// minified library.</summary>
    private static bool IsScriptSource(string path)
    {
        var name = Path.GetFileName(path);
        var copied = new[] { "content-zone-edit.js", "content-zone-drag.js", "page-upsert.js", "page-zones-edit.js", "form-components.js", "relation-modal.js", "relation-children.js" };
        return !name.EndsWith(".min.js", StringComparison.Ordinal)
               && !(path.Contains($"wwwroot{Path.DirectorySeparatorChar}js") && copied.Contains(name));
    }

    private static HashSet<string> Placeholders(string text) =>
        Placeholder.Matches(text.Replace("{{", string.Empty).Replace("}}", string.Empty)).Select(m => m.Groups[1].Value).ToHashSet();

    /// <summary>The C# string literal starting at <paramref name="start"/> (just past its opening quote), its
    /// interpolations as <c>{0}</c>, <c>{1}</c>…; null when it continues with <c>+</c> (a built-up message).</summary>
    private static string? ReadLiteral(string source, int start, bool interpolated)
    {
        var text = new StringBuilder();
        var index = 0;
        var i = start;
        while (i < source.Length)
        {
            var c = source[i];
            if (c == '\\' && i + 1 < source.Length)
            {
                text.Append(Regex.Unescape(source.Substring(i, 2)));
                i += 2;
                continue;
            }

            if (c == '"')
                break;
            if (interpolated && c == '{')
            {
                if (i + 1 < source.Length && source[i + 1] == '{')
                {
                    text.Append('{');
                    i += 2;
                    continue;
                }

                i = SkipInterpolation(source, i);
                text.Append('{').Append(index++).Append('}');
                continue;
            }

            if (interpolated && c == '}' && i + 1 < source.Length && source[i + 1] == '}')
            {
                text.Append('}');
                i += 2;
                continue;
            }

            text.Append(c);
            i++;
        }

        var rest = source[(i + 1)..].TrimStart();
        return rest.StartsWith('+') ? null : text.ToString();
    }

    private static int SkipInterpolation(string source, int open)
    {
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            switch (source[i])
            {
                case '"':
                    i++;
                    while (i < source.Length && source[i] != '"')
                        i += source[i] == '\\' ? 2 : 1;
                    break;
                case '{':
                    depth++;
                    break;
                case '}':
                    if (--depth == 0)
                        return i + 1;
                    break;
            }
        }

        return source.Length;
    }
}
