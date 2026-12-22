using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using NUnit.Framework;

namespace WebWayCMS.Host.Tests.Permissions;

/// <summary>
/// Who may do what is decided by the permission rules: no CMS package checks a role by name. A role is named only by the
/// default rules a package declares and by the system Admin grant, neither of which is a check.
/// </summary>
[TestFixture]
public class NoHardCodedRoleChecksTests
{
    private static readonly Regex RoleCheck = new(
        @"\.IsInRole\s*\(|Authorize\s*\(\s*Roles\s*=|\bRequireRole\s*\(|\bRequireRoles\s*\(",
        RegexOptions.Compiled);

    private static string RepositoryRoot([CallerFilePath] string here = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(here)!);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "WebWayCMS.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found above " + here);
    }

    /// <summary>The CMS's own sources: every package folder, not the tests, the TestHost submodule or build output.</summary>
    private static IEnumerable<string> CmsSources()
    {
        var root = RepositoryRoot();
        return Directory.EnumerateDirectories(root, "WebWayCMS.*")
            .Where(d => !string.Equals(Path.GetFileName(d), "WebWayCMS.TestHost", StringComparison.Ordinal))
            .SelectMany(d => Directory.EnumerateFiles(d, "*.*", SearchOption.AllDirectories))
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".cshtml", StringComparison.Ordinal))
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"));
    }

    [Test]
    public void NoPackage_ChecksARoleByName()
    {
        var root = RepositoryRoot();
        var found = CmsSources()
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, index)))
            .Where(x => RoleCheck.IsMatch(x.line))
            .Select(x => $"{Path.GetRelativePath(root, x.file)}:{x.index + 1}: {x.line.Trim()}")
            .ToList();

        Assert.That(found, Is.Empty,
            "Check a permission ([RequirePermission], IPermissionService, the lifecycle gate) instead of a role; a role's rights are default rules.");
    }

    [Test]
    public void TheScan_SeesThePackagesAndTheirViews()
    {
        var sources = CmsSources().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(sources, Has.Some.EndsWith("AdminContentController.cs"));
            Assert.That(sources, Has.Some.EndsWith("_ManageNav.cshtml"));
            Assert.That(RoleCheck.IsMatch("if (User.IsInRole(\"Admin\"))"), Is.True);
            Assert.That(RoleCheck.IsMatch("[Authorize(Roles = \"Admin\")]"), Is.True);
            Assert.That(RoleCheck.IsMatch(".RequireRole(\"Admin\")"), Is.True);
            Assert.That(RoleCheck.IsMatch("await _users.IsInRoleAsync(user, role)"), Is.False);
        });
    }
}
