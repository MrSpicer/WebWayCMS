using System.Reflection;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

using ModelContextProtocol.Server;

using NUnit.Framework;

using WebWayCMS.ContentApi;
using WebWayCMS.Mcp;

namespace WebWayCMS.Host.Tests;

/// <summary>The management API does what the MCP content tools do: a tool added without an endpoint fails here.</summary>
[TestFixture]
public class ContentApiParityTests
{
    private const string Item = "/items/{type}/{id:guid}";
    private const string Version = "/items/{type}/versions/{versionId:guid}";
    private const string Children = Item + "/children/{childType}";

    private static readonly Dictionary<string, string> EndpointOf = new()
    {
        ["list_content_types"] = "GET /types",
        ["describe_content_type"] = "GET /types/{type}",
        ["list_registry"] = "GET /types/{type}/registry",
        ["get_registry_properties"] = "GET /types/{type}/registry/{name}",
        ["list_secondary_content"] = "GET /types/{type}/lists/{key}",
        ["list_content"] = "GET /items/{type}",
        ["create_content"] = "POST /items/{type}",
        ["get_content"] = "GET " + Item,
        ["get_child"] = "GET " + Item,
        ["update_content"] = "PATCH " + Item,
        ["update_child"] = "PATCH " + Item,
        ["delete_content"] = "DELETE " + Item,
        ["delete_child"] = "DELETE " + Item,
        ["get_content_state"] = "GET " + Item + "/state",
        ["publish_content"] = "POST " + Item + "/publish",
        ["unpublish_content"] = "POST " + Item + "/unpublish",
        ["review_content"] = "POST " + Item + "/review",
        ["create_variant"] = "POST " + Item + "/variants",
        ["delete_variant"] = "DELETE " + Item + "/variants",
        ["list_children"] = "GET " + Children,
        ["create_child"] = "POST " + Children,
        ["reorder_children"] = "PUT " + Children + "/order",
        ["move_child"] = "POST " + Item + "/move",
        ["list_versions"] = "GET " + Item + "/versions",
        ["list_child_versions"] = "GET " + Item + "/versions",
        ["get_version"] = "GET " + Version,
        ["get_child_version"] = "GET " + Version,
        ["restore_version"] = "POST " + Version + "/restore",
        ["restore_child_version"] = "POST " + Version + "/restore",
        ["delete_version"] = "DELETE " + Version,
        ["delete_child_version"] = "DELETE " + Version,
        ["list_deleted_content"] = "GET /recycle-bin",
        ["restore_deleted_content"] = "POST /recycle-bin/{entryId:guid}/restore",
        ["purge_deleted_content"] = "DELETE /recycle-bin/{entryId:guid}",
        ["empty_recycle_bin"] = "DELETE /recycle-bin",
    };

    private static IEnumerable<string> Tools()
        => new[] { typeof(ContentToolset), typeof(VersionToolset), typeof(ChildContentToolset), typeof(RecycleBinToolset) }
            .SelectMany(t => t.GetMethods())
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>();

    private static IEnumerable<string> Endpoints()
        => from controller in typeof(ContentApiController).Assembly.GetTypes()
           where controller.IsSubclassOf(typeof(ContentApiController)) && controller != typeof(ContentApiDocumentController)
           let root = "/" + controller.GetCustomAttribute<RouteAttribute>()!.Template
           from action in controller.GetMethods()
           from verb in action.GetCustomAttributes<HttpMethodAttribute>()
           let path = (verb.Template == null ? root : $"{root}/{verb.Template}")[ContentApiController.BasePath.Length..]
           select $"{verb.HttpMethods.Single()} {path}";

    [Test]
    public void EveryContentTool_HasAnEndpoint() => Assert.That(Tools(), Is.EquivalentTo(EndpointOf.Keys));

    [Test]
    public void EveryEndpoint_HasAContentTool() => Assert.That(Endpoints(), Is.EquivalentTo(EndpointOf.Values.Distinct()));
}
