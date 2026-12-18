using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

using NUnit.Framework;

using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Forms.Tests.Localization;

[TestFixture]
public class CmsValidationMessageProviderTests
{
    private static ValidationMetadataProviderContext Context(params object[] attributes)
    {
        var key = ModelMetadataIdentity.ForType(typeof(string));
        var context = new ValidationMetadataProviderContext(key, ModelAttributes.GetAttributesForType(typeof(string)));
        foreach (var attribute in attributes)
            context.ValidationMetadata.ValidatorMetadata.Add(attribute);
        return context;
    }

    [Test]
    public void CreateValidationMetadata_AttributesWithoutAMessage_GetTheirEnglishText()
    {
        var required = new RequiredAttribute();
        var range = new System.ComponentModel.DataAnnotations.RangeAttribute(1, 5);
        var unknown = new RegularExpressionAttribute("x");

        new CmsValidationMessageProvider().CreateValidationMetadata(Context(required, range, unknown, "not an attribute"));

        Assert.Multiple(() =>
        {
            Assert.That(required.ErrorMessage, Is.EqualTo("The {0} field is required."));
            Assert.That(range.ErrorMessage, Is.EqualTo("The field {0} must be between {1} and {2}."));
            Assert.That(unknown.ErrorMessage, Is.Null);
        });
    }

    [Test]
    public void CreateValidationMetadata_OwnMessageOrResource_IsKept()
    {
        var own = new RequiredAttribute { ErrorMessage = "Mine." };
        var resourceType = new RequiredAttribute { ErrorMessageResourceType = typeof(string) };
        var resourceName = new RequiredAttribute { ErrorMessageResourceName = "Name" };

        new CmsValidationMessageProvider().CreateValidationMetadata(Context(own, resourceType, resourceName));

        Assert.Multiple(() =>
        {
            Assert.That(own.ErrorMessage, Is.EqualTo("Mine."));
            Assert.That(resourceType.ErrorMessage, Is.Null);
            Assert.That(resourceName.ErrorMessage, Is.Null);
        });
    }

    [Test]
    public void DefaultMessage_CoversTheCommonAttributes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CmsValidationMessageProvider.DefaultMessage(new EmailAddressAttribute()), Does.Contain("e-mail"));
            Assert.That(CmsValidationMessageProvider.DefaultMessage(new PhoneAttribute()), Does.Contain("phone"));
            Assert.That(CmsValidationMessageProvider.DefaultMessage(new UrlAttribute()), Does.Contain("URL"));
            Assert.That(CmsValidationMessageProvider.DefaultMessage(new StringLengthAttribute(5) { MinimumLength = 2 }),
                Does.Contain("minimum length of {2}"));
            Assert.That(CmsValidationMessageProvider.DefaultMessage(new StringLengthAttribute(5)),
                Is.EqualTo("The field {0} must be a string with a maximum length of {1}."));
            Assert.That(CmsValidationMessageProvider.DefaultMessage(new CompareAttribute("Other")), Is.EqualTo("'{0}' and '{1}' do not match."));
        });
    }

    [Test]
    public void CreateValidationMetadata_NullContext_Throws() =>
        Assert.That(() => new CmsValidationMessageProvider().CreateValidationMetadata(null!), Throws.ArgumentNullException);
}
