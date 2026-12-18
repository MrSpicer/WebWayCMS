using System.Globalization;
using System.Reflection;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Admin.Localization;

/// <summary>
/// Shows the admin's messages in its language (admin mode, every controller and Razor page): just before a result
/// runs it translates the ModelState errors a view or page renders and the <c>error</c> of a JSON reply
/// (<c>{ error = … }</c>), through <see cref="ICmsTextLocalizer.FindMessage"/>. Services keep building English
/// messages, which MCP and the logs read unchanged; a message no package translates stays English. Does nothing
/// under the neutral (English) culture.
/// </summary>
public sealed class MessageLocalizationFilter : IAsyncAlwaysRunResultFilter
{
    private const string ErrorProperty = "error";

    private readonly ICmsTextLocalizer _text;

    public MessageLocalizationFilter(ICmsTextLocalizer text)
    {
        _text = text ?? throw new ArgumentNullException(nameof(text));
    }

    public Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        if (!string.IsNullOrEmpty(CultureInfo.CurrentUICulture.Name))
        {
            TranslateModelState(context.ModelState);
            switch (context.Result)
            {
                case ObjectResult objectResult:
                    objectResult.Value = TranslateError(objectResult.Value);
                    break;
                case JsonResult jsonResult:
                    jsonResult.Value = TranslateError(jsonResult.Value);
                    break;
            }
        }

        return next();
    }

    private void TranslateModelState(ModelStateDictionary modelState)
    {
        foreach (var entry in modelState.Values)
        {
            for (var i = 0; i < entry.Errors.Count; i++)
            {
                var error = entry.Errors[i];
                if (_text.FindMessage(error.ErrorMessage) is { } translated)
                    entry.Errors[i] = new ModelError(translated);
            }
        }
    }

    /// <summary>A copy of <paramref name="value"/> (an anonymous <c>{ error, … }</c> object) with its error translated,
    /// or <paramref name="value"/> itself when it has no translatable <c>error</c>.</summary>
    private object? TranslateError(object? value)
    {
        var properties = value?.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var errorProperty = properties?.FirstOrDefault(p => p.Name == ErrorProperty && p.PropertyType == typeof(string));
        if (errorProperty is null || _text.FindMessage((string?)errorProperty.GetValue(value)) is not { } translated)
            return value;

        // The property names are kept as they are (the JSON key policy leaves dictionary keys alone).
        var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in properties!.Where(p => p.GetIndexParameters().Length == 0))
            copy[property.Name] = property == errorProperty ? translated : property.GetValue(value);
        return copy;
    }
}
