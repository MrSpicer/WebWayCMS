using System.Text.Json.Serialization;

using WebWayCMS.Data.Models;

namespace WebWayCMS.Services.ContentSeeding;

/// <summary>
/// One of a seed site's host names: a plain string (the name serves the public site and the admin), or
/// <c>{ "name": "…", "kind": "Public" | "Admin" | "Both" }</c>.
/// </summary>
[JsonConverter(typeof(ContentSeedHostnameJsonConverter))]
public sealed record ContentSeedHostname(string Name, SiteHostnameKind Kind = SiteHostnameKind.Both);
