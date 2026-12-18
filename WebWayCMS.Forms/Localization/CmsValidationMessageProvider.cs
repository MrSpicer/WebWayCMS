using System.ComponentModel.DataAnnotations;

using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace WebWayCMS.Forms.Localization;

/// <summary>
/// Gives the common validation attributes that carry no message of their own their framework's English text as
/// an explicit <see cref="ValidationAttribute.ErrorMessage"/>: MVC's DataAnnotations localization only translates
/// explicit messages, on the server and in the <c>data-val-*</c> attributes the client validation shows. Under the
/// neutral culture the text is the same as before.
/// </summary>
public sealed class CmsValidationMessageProvider : IValidationMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach (var attribute in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
        {
            if (attribute.ErrorMessage is not null || attribute.ErrorMessageResourceType is not null
                || attribute.ErrorMessageResourceName is not null)
                continue;

            if (DefaultMessage(attribute) is { } message)
                attribute.ErrorMessage = message;
        }
    }

    /// <summary>The attribute's default English text (as the framework words it), or null for one left alone.</summary>
    public static string? DefaultMessage(ValidationAttribute attribute) => attribute switch
    {
        RequiredAttribute => "The {0} field is required.",
        EmailAddressAttribute => "The {0} field is not a valid e-mail address.",
        PhoneAttribute => "The {0} field is not a valid phone number.",
        UrlAttribute => "The {0} field is not a valid fully-qualified http, https, or ftp URL.",
        StringLengthAttribute { MinimumLength: > 0 } =>
            "The field {0} must be a string with a minimum length of {2} and a maximum length of {1}.",
        StringLengthAttribute => "The field {0} must be a string with a maximum length of {1}.",
        CompareAttribute => "'{0}' and '{1}' do not match.",
        RangeAttribute => "The field {0} must be between {1} and {2}.",
        _ => null
    };
}
