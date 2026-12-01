using NSubstitute;

using WebWayCMS.ContentZones;
using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.ContentTypes;
using WebWayCMS.Pages;
using WebWayCMS.Services.Relations;

namespace WebWayCMS.Core.Tests.Inheritance;

/// <summary>
/// The content model the inheritance tests share: <c>faqs</c> (relations to a topic and to another FAQ),
/// <c>faqtopics</c> and <c>pages</c> handlers; widgets <c>Topic</c>, <c>Faq</c> and <c>Plain</c> (no
/// configuration type); a page controller <c>Configured</c> with a relation in its configuration.
/// </summary>
internal static class InheritanceTestSupport
{
    public static HandlerRegistryStub Handlers()
    {
        var faqs = Handler("faqs", "FAQ", new InheritFaqUpsertViewModel());
        var topics = Handler("faqtopics", "FAQ Topic", new InheritTopicUpsertViewModel());
        var pages = Handler("pages", "Page", new InheritTopicUpsertViewModel());
        return new HandlerRegistryStub([faqs, topics, pages]);
    }

    private static IAdminCrudHandler Handler(string key, string displayName, object upsert)
    {
        var handler = Substitute.For<IAdminCrudHandler>();
        handler.ContentType.Returns(key);
        handler.DisplayName.Returns(displayName);
        handler.CreateEmptyUpsertViewModel().Returns(upsert);
        return handler;
    }

    public static IWidgetRegistry Widgets()
    {
        var topic = Info("Topic", typeof(InheritTopicWidgetConfig));
        var faq = Info("Faq", typeof(InheritFaqWidgetConfig));
        var plain = Info("Plain", null);
        var widgets = Substitute.For<IWidgetRegistry>();
        widgets.GetByName("Topic").Returns(topic);
        widgets.GetByName("Faq").Returns(faq);
        widgets.GetByName("Plain").Returns(plain);
        widgets.GetAllComponents().Returns([topic, faq, plain]);
        return widgets;
    }

    private static WidgetRegistrationInfo Info(string name, Type? configType)
        => new() { Name = name, DisplayName = name, ConfigurationTypeName = configType?.FullName };

    public static IPageControllerRegistry PageControllers()
    {
        var info = new PageControllerInfo { Name = "Configured", ConfigurationType = typeof(InheritPageConfig) };
        var pages = Substitute.For<IPageControllerRegistry>();
        pages.GetByName("Configured").Returns(info);
        pages.GetAllControllers().Returns([info]);
        return pages;
    }

    public static ContentRelationRegistry Relations()
        => new(Handlers(), Widgets(), PageControllers());

    public static IContentTypeRegistry ContentTypes()
        => new ContentTypeRegistry([
            new ContentTypeDescriptor("faqs", typeof(ArticleDTO)),
            new ContentTypeDescriptor("faqtopics", typeof(ArticleListDTO)),
            new ContentTypeDescriptor("pages", typeof(PageDTO))
        ]);
}
