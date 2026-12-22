using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using WebWayCMS.Services.Permissions;

namespace WebWayCMS.Core.Tests.Permissions;

[TestFixture]
public class PermissionPolicyProviderTests
{
    private static PermissionPolicyProvider Provider()
    {
        var options = new AuthorizationOptions();
        options.AddPolicy("host", p => p.RequireClaim("x"));
        return new PermissionPolicyProvider(Options.Create(options));
    }

    [Test]
    public async Task APermissionPolicy_NeedsASignedInUserHoldingThePermission()
    {
        var policy = await Provider().GetPolicyAsync(new RequirePermissionAttribute("users.manage").Policy!);

        Assert.That(policy, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(policy!.Requirements.OfType<DenyAnonymousAuthorizationRequirement>(), Has.One.Items);
            Assert.That(policy.Requirements.OfType<PermissionRequirement>().Single().Permission, Is.EqualTo("users.manage"));
        });
    }

    [Test]
    public async Task OtherPolicies_AreTheDefaultProviders()
    {
        var provider = Provider();

        Assert.Multiple(async () =>
        {
            Assert.That((await provider.GetPolicyAsync("host"))!.Requirements.OfType<ClaimsAuthorizationRequirement>(), Has.One.Items);
            Assert.That(await provider.GetPolicyAsync("unknown"), Is.Null);
        });
    }

    [Test]
    public void NullName_Throws()
        => Assert.That(() => Provider().GetPolicyAsync(null!), Throws.ArgumentNullException);

    [Test]
    public void For_UsesTheGivenSchemes()
    {
        var policy = PermissionPolicyProvider.For("mcp.use", "Token");

        Assert.Multiple(() =>
        {
            Assert.That(policy.AuthenticationSchemes, Is.EqualTo(new[] { "Token" }));
            Assert.That(policy.Requirements.OfType<PermissionRequirement>().Single(), Is.EqualTo(new PermissionRequirement("mcp.use")));
        });
    }
}
