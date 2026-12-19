using NUnit.Framework;

using WebWayCMS;

namespace WebWayCMS.Host.Tests;

[TestFixture]
public class CspPolicyBuilderTests
{
    [Test]
    public void HeaderName_DefaultsToEnforcingHeader()
    {
        Assert.That(CspPolicyBuilder.HeaderName(new CspOptions()), Is.EqualTo("Content-Security-Policy"));
    }

    [Test]
    public void HeaderName_ReportOnly_UsesReportOnlyHeader()
    {
        var options = new CspOptions { ReportOnly = true };

        Assert.That(CspPolicyBuilder.HeaderName(options), Is.EqualTo("Content-Security-Policy-Report-Only"));
    }

    [Test]
    public void Build_Disabled_ReturnsEmpty()
    {
        var options = new CspOptions { Enabled = false };

        Assert.That(CspPolicyBuilder.Build(options), Is.Empty);
    }

    [Test]
    public void Build_Defaults_IncludeSecureBaseline()
    {
        var policy = CspPolicyBuilder.Build(new CspOptions());

        Assert.That(policy, Does.Contain("default-src 'self'"));
        Assert.That(policy, Does.Contain("script-src 'self' https://cdn.ckeditor.com"));
        Assert.That(policy, Does.Contain("object-src 'none'"));
        Assert.That(policy, Does.Contain("frame-ancestors 'none'"));
        // Directives are separated by "; ".
        Assert.That(policy, Does.Contain("; "));
    }

    [Test]
    public void Build_HostOverride_ReplacesSingleDirectiveKeepingOthers()
    {
        var options = new CspOptions
        {
            Directives = { ["script-src"] = "'self' https://my-cdn.example" },
        };

        var policy = CspPolicyBuilder.Build(options);

        Assert.That(policy, Does.Contain("script-src 'self' https://my-cdn.example"));
        Assert.That(policy, Does.Not.Contain("script-src 'self' https://cdn.ckeditor.com"));
        // Unspecified directives keep their CMS defaults.
        Assert.That(policy, Does.Contain("default-src 'self'"));
    }

    [Test]
    public void Build_HostAddsNewDirective_AppendsIt()
    {
        var options = new CspOptions
        {
            Directives = { ["form-action"] = "'self'" },
        };

        var policy = CspPolicyBuilder.Build(options);

        Assert.That(policy, Does.Contain("form-action 'self'"));
    }

    [Test]
    public void Build_HostEmptiesDirective_DropsIt()
    {
        var options = new CspOptions
        {
            Directives = { ["object-src"] = "" },
        };

        var policy = CspPolicyBuilder.Build(options);

        Assert.That(policy, Does.Not.Contain("object-src"));
        // Other defaults remain.
        Assert.That(policy, Does.Contain("default-src 'self'"));
    }

    [Test]
    public void BuildForPreview_Defaults_AllowsSameOriginFraming()
    {
        var policy = CspPolicyBuilder.BuildForPreview(new CspOptions());

        Assert.Multiple(() =>
        {
            Assert.That(policy, Does.Contain("frame-ancestors 'self'"));
            Assert.That(policy, Does.Not.Contain("frame-ancestors 'none'"));
            Assert.That(policy, Does.Contain("default-src 'self'"));
        });
    }

    [Test]
    public void BuildForPreview_HostFrameAncestors_Wins()
    {
        var options = new CspOptions
        {
            Directives = { ["frame-ancestors"] = "'none'" },
        };

        Assert.That(CspPolicyBuilder.BuildForPreview(options), Does.Contain("frame-ancestors 'none'"));
    }

    [Test]
    public void BuildForPreview_Disabled_ReturnsEmpty()
    {
        Assert.That(CspPolicyBuilder.BuildForPreview(new CspOptions { Enabled = false }), Is.Empty);
    }

    [Test]
    public void Build_Defaults_StillDenyFraming()
    {
        Assert.That(CspPolicyBuilder.Build(new CspOptions()), Does.Contain("frame-ancestors 'none'"));
    }

    [Test]
    public void Build_Defaults_AllowStylesAndFontsFromNoCdnButCKEditor()
    {
        var policy = CspPolicyBuilder.Build(new CspOptions());

        Assert.Multiple(() =>
        {
            Assert.That(policy, Does.Contain("style-src 'self' 'unsafe-inline' https://cdn.ckeditor.com;"));
            Assert.That(policy, Does.Contain("font-src 'self';"));
        });
    }

    [Test]
    public void Build_Defaults_PinCKEditorScriptsToTheLoadedRelease()
    {
        Assert.That(CspPolicyBuilder.Build(new CspOptions()),
            Does.Contain("script-src 'self' https://cdn.ckeditor.com/ckeditor5/46.1.1/;"));
    }

    [Test]
    public void Build_Defaults_AllowCKEditorLicenseValidation()
    {
        Assert.That(CspPolicyBuilder.Build(new CspOptions()),
            Does.Contain("connect-src 'self' https://proxy-event.ckeditor.com;"));
    }

    [Test]
    public void Build_Defaults_LimitFormsToTheSite()
    {
        Assert.That(CspPolicyBuilder.Build(new CspOptions()), Does.EndWith("form-action 'self'"));
    }

    [Test]
    public void Build_FormActionSources_AreAppendedOnceEach()
    {
        var options = new CspOptions
        {
            FormActionSources = { "https://accounts.google.com", " https://github.com ", "HTTPS://ACCOUNTS.GOOGLE.COM", " " },
        };

        Assert.That(CspPolicyBuilder.Build(options),
            Does.EndWith("form-action 'self' https://accounts.google.com https://github.com"));
    }

    [Test]
    public void Build_HostFormActionDirective_ReplacesTheSources()
    {
        var options = new CspOptions
        {
            FormActionSources = { "https://accounts.google.com" },
            Directives = { ["form-action"] = "'self' https://sso.example" },
        };

        var policy = CspPolicyBuilder.Build(options);

        Assert.That(policy, Does.Contain("form-action 'self' https://sso.example"));
        Assert.That(policy, Does.Not.Contain("accounts.google.com"));
    }

    [Test]
    public void Build_HostAddsADirectiveTheCmsLacks_AppendsItLast()
    {
        var options = new CspOptions
        {
            Directives = { ["report-uri"] = "/csp-report" },
        };

        Assert.That(CspPolicyBuilder.Build(options), Does.EndWith("form-action 'self'; report-uri /csp-report"));
    }
}
