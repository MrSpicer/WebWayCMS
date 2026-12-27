using NUnit.Framework;

namespace WebWayCMS.Host.Tests;

/// <summary>What a host gets with the kernel alone: this project references nothing else of the CMS.</summary>
[TestFixture]
public class KernelPackageTests
{
    [Test]
    public void TheKernel_BringsNoModuleIdentityOrMcpAssembly()
    {
        var assemblies = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").Select(f => Path.GetFileNameWithoutExtension(f)!).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(assemblies.Where(a => a.StartsWith("WebWayCMS.", StringComparison.Ordinal) && !a.EndsWith(".Tests", StringComparison.Ordinal)),
                Is.EquivalentTo(new[]
                {
                    "WebWayCMS.ContentZones", "WebWayCMS.Core", "WebWayCMS.Data", "WebWayCMS.Forms", "WebWayCMS.Kernel",
                    "WebWayCMS.Presentation", "WebWayCMS.Routing"
                }));
            Assert.That(assemblies.Where(a => a.StartsWith("ModelContextProtocol", StringComparison.Ordinal) || a.Contains("Identity", StringComparison.Ordinal)), Is.Empty);
        });
    }
}
