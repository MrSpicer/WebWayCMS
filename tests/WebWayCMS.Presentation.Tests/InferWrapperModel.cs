using WebWayCMS.Models.Article;

namespace WebWayCMS.Presentation.Tests;

/// <summary>A widget view model that holds the content item it renders in a property (like the FAQ detail model).</summary>
public sealed class InferWrapperModel
{
    public string Heading { get; init; } = string.Empty;

    public ArticleViewModel? Missing { get; init; }

    public ArticleViewModel? Article { get; init; }
}
