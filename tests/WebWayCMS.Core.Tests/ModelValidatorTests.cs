using NUnit.Framework;

using WebWayCMS.Models.ContentBlock;
using WebWayCMS.Models.ContentZone;
using WebWayCMS.Security;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ModelValidatorTests
{
    [Test]
    public void Validate_NullModel_Throws()
    {
        Assert.That(() => ModelValidator.Validate(null!), Throws.ArgumentNullException);
    }

    [Test]
    public void Validate_ValidModel_ReturnsNull()
    {
        var vm = new ContentBlockUpsertViewModel { Title = "T", Content = "c" };

        Assert.That(ModelValidator.Validate(vm), Is.Null);
    }

    [Test]
    public void Validate_EmptyRequiredTitle_ReturnsFailure()
    {
        var vm = new ContentBlockUpsertViewModel { Title = "", Content = "c" };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("Title"));
        });
    }

    [Test]
    public void Validate_AWrongLinkOrAddress_IsRefusedAtItsField()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ModelValidator.Validate(new FixtureLinkForm()), Is.Null);
            Assert.That(ModelValidator.Validate(new FixtureLinkForm { Link = "/ok", Contact = "a@example.com" }), Is.Null);
            Assert.That(ModelValidator.Validate(new FixtureLinkForm { Link = "javascript:alert(1)" })!.ErrorField, Is.EqualTo("Link"));
            Assert.That(ModelValidator.Validate(new FixtureLinkForm { Contact = "nobody" })!.ErrorField, Is.EqualTo("Contact"));
        });
    }

    [TestCase("https://example.com/a", true)]
    [TestCase("HTTP://example.com", true)]
    [TestCase("", true)]
    [TestCase("/a", false)]
    [TestCase("mailto:a@example.com", false)]
    public void Validate_ACanonicalUrl_IsAnAbsoluteWebAddress(string url, bool valid)
        => Assert.That(ModelValidator.Validate(new Controllers.PageConfiguration { CanonicalUrl = url }), valid ? Is.Null : Is.Not.Null);

    [Test]
    public void Validate_WhitespaceRequiredField_ReturnsFailure()
    {
        var vm = new ContentBlockUpsertViewModel { Title = "T", Content = "   " };

        var result = ModelValidator.Validate(vm);

        Assert.That(result!.Success, Is.False);
        Assert.That(result.ErrorField, Is.EqualTo("Content"));
    }

    [Test]
    public void Validate_FormPropertyOnlyRequired_ReturnsFailureWithLabel()
    {
        var vm = new ContentZoneItemUpsertViewModel { ComponentName = "" };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("ComponentName"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Component Name is required."));
        });
    }

    [Test]
    public void Validate_FormPropertyOnlyRequired_NonEmpty_Passes()
    {
        var vm = new ContentZoneItemUpsertViewModel { ComponentName = "ContentBlock" };

        Assert.That(ModelValidator.Validate(vm), Is.Null);
    }

    [Test]
    public void Validate_ReportsPascalCaseErrorField_NotCamelCase()
    {
        var vm = new ContentBlockUpsertViewModel { Title = "T", Content = "" };

        var result = ModelValidator.Validate(vm);

        Assert.That(result!.ErrorField, Is.EqualTo("Content"));
        Assert.That(result.ErrorField, Is.Not.EqualTo("content"));
    }

    [Test]
    public void Validate_NullRequiredValue_FailsWithPropertyNameLabel()
    {
        var vm = new ValidatorProbe { Optional = null };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("Optional"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Optional is required."));
        });
    }

    [Test]
    public void Validate_NonNullNonStringRequiredValue_Passes()
    {
        var vm = new ValidatorProbe { Optional = Guid.NewGuid(), Count = 5 };

        Assert.That(ModelValidator.Validate(vm), Is.Null);
    }

    [Test]
    public void Validate_BelowMin_ReturnsFailure()
    {
        var vm = new ConstraintProbe { Count = 0 };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("Count"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Count must be at least 1."));
        });
    }

    [Test]
    public void Validate_AboveMax_ReturnsFailure()
    {
        var vm = new ConstraintProbe { Count = 11 };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("Count"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Count must be at most 10."));
        });
    }

    [Test]
    public void Validate_WithinRange_Passes()
    {
        var vm = new ConstraintProbe { Count = 5 };

        Assert.That(ModelValidator.Validate(vm), Is.Null);
    }

    [Test]
    public void Validate_OverMaxLength_ReturnsFailure()
    {
        var vm = new ConstraintProbe { Count = 5, Short = "too long" };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("Short"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Short must not exceed 5 characters."));
        });
    }

    [Test]
    public void Validate_PatternMismatch_UsesThePatternErrorMessage()
    {
        var vm = new ConstraintProbe { Count = 5, Code = "ABC" };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("Code"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Lowercase only."));
        });
    }

    [Test]
    public void Validate_PatternMismatch_WithoutMessage_FallsBackToPropertyName()
    {
        var vm = new UnconstrainedProbe { Anything = "ABC" };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorField, Is.EqualTo("Anything"));
            Assert.That(result.ErrorMessage, Is.EqualTo("Anything has an invalid format."));
        });
    }

    [Test]
    public void Validate_AllConstraintsSatisfied_Passes()
    {
        var vm = new ConstraintProbe { Count = 5, Short = "ok", Code = "abc" };

        Assert.That(ModelValidator.Validate(vm), Is.Null);
    }

    [Test]
    public void Validate_MinOnlyViolation_ReturnsFailure()
    {
        var vm = new MinOnlyProbe { Count = 3 };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("Count must be at least 5."));
        });
    }

    [Test]
    public void Validate_MaxOnlyViolation_ReturnsFailure()
    {
        var vm = new MaxOnlyProbe { Count = 9 };

        var result = ModelValidator.Validate(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result!.Success, Is.False);
            Assert.That(result.ErrorMessage, Is.EqualTo("Count must be at most 5."));
        });
    }

    [Test]
    public void Validate_EmptyOptionalPatternField_Passes()
    {
        // HTML pattern semantics: an empty optional field is not format-checked.
        Assert.That(ModelValidator.Validate(new UnconstrainedProbe { Anything = string.Empty }), Is.Null);
    }

    [Test]
    public void Validate_Pattern_MustMatchTheWholeValue()
    {
        var result = ModelValidator.Validate(new UnanchoredProbe { Slug = "Bad Value!-" });

        Assert.Multiple(() =>
        {
            Assert.That(result!.ErrorField, Is.EqualTo("Slug"));
            Assert.That(ModelValidator.Validate(new UnanchoredProbe { Slug = "good-value" }), Is.Null);
        });
    }
}
