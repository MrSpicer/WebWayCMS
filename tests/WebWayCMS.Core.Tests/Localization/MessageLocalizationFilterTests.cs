using System.Globalization;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Admin.Localization;
using WebWayCMS.Forms.Localization;

namespace WebWayCMS.Core.Tests.Localization;

[TestFixture]
public class MessageLocalizationFilterTests
{
    private ICmsTextLocalizer _text = null!;
    private CultureInfo _previous = null!;

    [SetUp]
    public void SetUp()
    {
        _previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("fr");
        _text = Substitute.For<ICmsTextLocalizer>();
        _text.FindMessage(default).ReturnsForAnyArgs((string?)null);
        _text.FindMessage("Item not found.").Returns("Élément introuvable.");
    }

    [TearDown]
    public void TearDown() => CultureInfo.CurrentUICulture = _previous;

    private static ResultExecutingContext Context(IActionResult result) =>
        new(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), [], result, new object());

    private async Task<ResultExecutingContext> RunAsync(IActionResult result, Action<ResultExecutingContext>? arrange = null)
    {
        var context = Context(result);
        arrange?.Invoke(context);
        var called = false;
        await new MessageLocalizationFilter(_text).OnResultExecutionAsync(context, () =>
        {
            called = true;
            return Task.FromResult<ResultExecutedContext>(null!);
        });
        Assert.That(called, Is.True);
        return context;
    }

    [Test]
    public async Task OnResultExecution_ModelStateErrors_AreTranslatedWhenKnown()
    {
        var context = await RunAsync(new ViewResult(), c =>
        {
            c.ModelState.AddModelError("a", "Item not found.");
            c.ModelState.AddModelError("a", "Unknown.");
        });

        var errors = context.ModelState["a"]!.Errors.Select(e => e.ErrorMessage).ToList();
        Assert.That(errors, Is.EqualTo(new[] { "Élément introuvable.", "Unknown." }));
    }

    [Test]
    public async Task OnResultExecution_ObjectResultError_IsReplacedByATranslatedCopy()
    {
        var result = new BadRequestObjectResult(new { error = "Item not found.", field = "Title" });

        await RunAsync(result);

        var value = (IDictionary<string, object?>)result.Value!;
        Assert.Multiple(() =>
        {
            Assert.That(value["error"], Is.EqualTo("Élément introuvable."));
            Assert.That(value["field"], Is.EqualTo("Title"));
        });
    }

    [Test]
    public async Task OnResultExecution_JsonResultError_IsTranslated()
    {
        var result = new JsonResult(new { error = "Item not found." });

        await RunAsync(result);

        Assert.That(((IDictionary<string, object?>)result.Value!)["error"], Is.EqualTo("Élément introuvable."));
    }

    [Test]
    public async Task OnResultExecution_ValuesWithoutATranslatableError_AreKept()
    {
        var untranslated = new { error = "Unknown." };
        var nonString = new { error = 5 };
        var noError = new { success = true };
        var results = new[]
        {
            new ObjectResult(untranslated), new ObjectResult(nonString), new ObjectResult(noError), new ObjectResult(null)
        };

        foreach (var result in results)
            await RunAsync(result);

        Assert.Multiple(() =>
        {
            Assert.That(results[0].Value, Is.SameAs(untranslated));
            Assert.That(results[1].Value, Is.SameAs(nonString));
            Assert.That(results[2].Value, Is.SameAs(noError));
            Assert.That(results[3].Value, Is.Null);
        });
    }

    [Test]
    public async Task OnResultExecution_NeutralCulture_ChangesNothing()
    {
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        var value = new { error = "Item not found." };
        var result = new ObjectResult(value);

        await RunAsync(result);

        Assert.That(result.Value, Is.SameAs(value));
    }

    [Test]
    public void Ctor_And_OnResultExecution_NullArguments_Throw()
    {
        var filter = new MessageLocalizationFilter(_text);

        Assert.Multiple(() =>
        {
            Assert.That(() => new MessageLocalizationFilter(null!), Throws.ArgumentNullException);
            Assert.That(() => filter.OnResultExecutionAsync(null!, () => Task.FromResult<ResultExecutedContext>(null!)),
                Throws.ArgumentNullException);
            Assert.That(() => filter.OnResultExecutionAsync(Context(new EmptyResult()), null!), Throws.ArgumentNullException);
        });
    }
}
