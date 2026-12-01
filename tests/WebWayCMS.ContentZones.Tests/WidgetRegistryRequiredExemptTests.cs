using System.Text.Json;
using System.Threading;

using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Attributes;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Forms;

namespace WebWayCMS.ContentZones.Tests;

[TestFixture]
public class WidgetRegistryRequiredExemptTests
{
    private WidgetRegistry _registry = null!;

    [SetUp]
    public void SetUp()
    {
        var service = Substitute.For<IWidgetRegistrationService>();
        var properties = new List<FormPropertyInfo>
        {
            new() { Name = "FaqId", Label = "FAQ", IsRequired = true },
            new() { Name = "Code", Label = "Code", MaxLength = 2 }
        };
        var versionId = Guid.NewGuid();
        service.GetActiveAsync(Arg.Any<CancellationToken>()).Returns(new List<WidgetRegistrationDTO>
        {
            new()
            {
                ComponentName = "Inherit",
                DisplayName = "Inherit",
                Category = "General",
                ConfigurationTypeName = typeof(InheritConfig).FullName,
                PropertyDefinitionsJson = JsonSerializer.Serialize(properties),
                IsActive = true,
                VersionId = versionId,
                Version = new ContentVersion { Id = versionId, Node = new ContentNode { Id = Guid.NewGuid() } }
            }
        });

        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IWidgetRegistrationService)).Returns(service);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);
        _registry = new WidgetRegistry(scopeFactory);
    }

    [Test]
    public void ValidateConfiguration_ExemptField_SkipsRequiredOnly()
    {
        var errors = _registry.ValidateConfiguration(
            "Inherit", "{\"Code\":\"abc\",\"FaqId@inherit\":{\"type\":\"faqs\"}}", WidgetDisplayMode.Single, ["faqid"]);

        Assert.Multiple(() =>
        {
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.Contain("Code"));
        });
    }

    [Test]
    public void ValidateConfiguration_NotExempt_RequiredStillApplies()
    {
        var errors = _registry.ValidateConfiguration("Inherit", "{\"FaqId@inherit\":{\"type\":\"faqs\"}}", WidgetDisplayMode.Single);

        Assert.That(errors, Is.EqualTo(new[] { "FAQ is required." }));
    }

    [Test]
    public void ValidateConfiguration_NullExempt_Throws()
    {
        Assert.That(() => _registry.ValidateConfiguration("Inherit", "{}", null, null!), Throws.ArgumentNullException);
    }
}
