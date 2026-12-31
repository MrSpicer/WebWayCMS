using System.Linq.Expressions;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Controllers.Admin.Handlers;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services;
using WebWayCMS.Data.Services.Sites;
using WebWayCMS.Data.Services.Variants;
using WebWayCMS.Mapping;
using WebWayCMS.Models.Article;
using WebWayCMS.Services.ContentWriting;
using WebWayCMS.Services.Relations;
using WebWayCMS.Models.Shared;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class ArticleModelTests
{
    private IContentStore<ArticleDTO> _store = null!;
    private IContentStore<ArticleListDTO> _listStore = null!;
    private IChangeSetScope _changeSetScope = null!;
    private IMapper _mapper = null!;
    private ArticleModel _model = null!;
    private ArticleReader _reader = null!;
    private ArticleAdminHandler _admin = null!;

    /// <summary>The articles the store's predicate queries run over (current drafts and read-context alike).</summary>
    private List<ArticleDTO> _articles = null!;

    [SetUp]
    public void SetUp()
    {
        _store = Substitute.For<IContentStore<ArticleDTO>>();
        _listStore = Substitute.For<IContentStore<ArticleListDTO>>();
        _changeSetScope = Substitute.For<IChangeSetScope>();
        _mapper = TestSupport.CreateMapper();
        _model = new ArticleModel(_store, _mapper, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes()));
        _reader = new ArticleReader(_store, _listStore, _mapper);
        _admin = new ArticleAdminHandler(_model, _store, _listStore, _mapper);

        _articles = new List<ArticleDTO>();
        _store.FindAsync(Arg.Any<Expression<Func<ArticleDTO, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(c => _articles.Where(c.Arg<Expression<Func<ArticleDTO, bool>>>().Compile()).ToList());
        _store.FindCurrentDraftsAsync(Arg.Any<Expression<Func<ArticleDTO, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(c => _articles.Where(c.Arg<Expression<Func<ArticleDTO, bool>>>().Compile()).ToList());
        _store.FindRelatedAsync(ArticleModel.ListRelation, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => _articles.Where(a => a.Version.TargetOf(ArticleModel.ListRelation) == c.ArgAt<Guid>(1)).ToList());
        _store.FindCurrentDraftsRelatedAsync(ArticleModel.ListRelation, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => _articles.Where(a => a.Version.TargetOf(ArticleModel.ListRelation) == c.ArgAt<Guid>(1)).ToList());
        _store.GetAllCurrentDraftsAsync(Arg.Any<CancellationToken>()).Returns(_ => _articles.ToList());
        _store.FindCurrentDraftsRelatedPageAsync(ArticleModel.ListRelation, Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(c => ContentPage<ArticleDTO>.From(
                _articles.Where(a => a.Version.TargetOf(ArticleModel.ListRelation) == c.ArgAt<Guid>(1)), c.ArgAt<int>(2), c.ArgAt<int>(3)));
        _store.FindCurrentDraftsRelatedInChainPageAsync(ArticleModel.ListRelation, Arg.Any<Guid>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(c => ContentPage<ArticleDTO>.From(
                _articles.Where(a => a.Version.TargetOf(ArticleModel.ListRelation) == c.ArgAt<Guid>(1)), c.ArgAt<int>(2), c.ArgAt<int>(3)));
        _store.GetCurrentDraftsPageAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(c => ContentPage<ArticleDTO>.From(_articles, c.ArgAt<int>(0), c.ArgAt<int>(1)));
        _store.GetCurrentDraftsInChainPageAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(c => ContentPage<ArticleDTO>.From(_articles, c.ArgAt<int>(0), c.ArgAt<int>(1)));
        _listStore.GetAllCurrentDraftsInChainAsync(Arg.Any<CancellationToken>()).Returns(new List<ArticleListDTO>());
    }

    private static ArticleDTO Article(Guid listNodeId, string title = "T", string slug = "s", Guid? nodeId = null,
        int version = 0, DateTime? created = null, DateTime? published = null)
    {
        var versionId = Guid.NewGuid();
        return new ArticleDTO
        {
            VersionId = versionId,
            Body = "b",
            AuthorName = "a",
            Summary = "sum",
            Version = new ContentVersion
            {
                Id = versionId,
                Node = new ContentNode { Id = nodeId ?? Guid.NewGuid(), CreatedUtc = created ?? DateTime.UtcNow },
                Title = title,
                Slug = slug,
                VersionNumber = version,
                PublishStartUtc = published,
                State = ContentVersionState.Draft,
                Relations = [new ContentRelation { SourceVersionId = versionId, TargetNodeId = listNodeId, Name = ArticleModel.ListRelation, Kind = RelationKind.Containment }]
            }
        };
    }

    private static ArticleListDTO List(Guid nodeId, string title = "L") => new()
    {
        VersionId = Guid.NewGuid(),
        Version = new ContentVersion
        {
            Node = new ContentNode { Id = nodeId, CreatedUtc = DateTime.UtcNow },
            Title = title,
            Slug = "list",
            State = ContentVersionState.Published
        }
    };

    private static IQueryCollection Query(string key, string value)
        => new QueryCollection(new Dictionary<string, StringValues> { [key] = value });

    private static ArticleUpsertViewModel ValidUpsert(Guid listId, Guid? nodeId = null, string? slug = null) => new()
    {
        NodeId = nodeId,
        Title = "My Post",
        Slug = slug,
        Body = "<p>b</p>",
        AuthorName = "a",
        ArticleListId = listId
    };

    /// <summary>Makes <paramref name="listNodeId"/> an existing list for the save-path check.</summary>
    private void ListExists(Guid listNodeId)
        => _listStore.GetCurrentDraftAsync(listNodeId, Arg.Any<CancellationToken>()).Returns(List(listNodeId));

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new ArticleModel(null!, _mapper, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ArticleAdminHandler(_model, _store, null!, _mapper), Throws.ArgumentNullException);
            Assert.That(() => new ArticleModel(_store, null!, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
            Assert.That(() => new ArticleModel(_store, _mapper, new ContentWriteServices(null!, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes())), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Metadata_IsATopLevelArticlesType()
    {
        var handler = (IAdminCrudHandler)_admin;
        Assert.Multiple(() =>
        {
            Assert.That(handler.ContentType, Is.EqualTo("articles"));
            Assert.That(handler.DisplayName, Is.EqualTo("Article"));
            Assert.That(handler.IndexViewPath, Is.EqualTo("~/Views/AdminArticle/Articles.cshtml"));
            Assert.That(handler.UpsertViewPath, Is.EqualTo("~/Views/AdminArticle/Upsert.cshtml"));
            Assert.That(handler.SupportsPublishing, Is.True);
            Assert.That(handler.CreateEmptyUpsertViewModel(), Is.TypeOf<ArticleUpsertViewModel>());
        });
    }

    // ─── public reads ─────────────────────────────────────────────────────────

    // An article whose list is not visible is hidden by the store (containment visibility, covered by
    // the Data tests), so the model maps whatever the store returns.

    [Test]
    public async Task GetViewModelAsync_MapsTheStoreResult()
    {
        var listId = Guid.NewGuid();
        var article = Article(listId);
        var nodeId = article.Version.Node.Id;
        _store.GetAsync(nodeId, Arg.Any<CancellationToken>()).Returns(article);

        var vm = await _reader.GetViewModelAsync(nodeId);

        Assert.Multiple(async () =>
        {
            Assert.That(vm!.NodeId, Is.EqualTo(nodeId));
            Assert.That(vm.Summary, Is.EqualTo("sum"));
            Assert.That(vm.ArticleListId, Is.EqualTo(listId));
            Assert.That(await _reader.GetViewModelAsync(Guid.NewGuid()), Is.Null, "article missing or hidden");
        });
    }

    [Test]
    public async Task GetBySlugAsync_MapsTheStoreResult()
    {
        _store.GetBySlugAsync("post", Arg.Any<CancellationToken>()).Returns(Article(Guid.NewGuid(), slug: "post"));

        Assert.Multiple(async () =>
        {
            Assert.That((await _reader.GetBySlugAsync("post"))!.Slug, Is.EqualTo("post"));
            Assert.That(await _reader.GetBySlugAsync("missing"), Is.Null);
        });
    }

    [Test]
    public async Task GetPublishedSlugsAsync_ReturnsEachCulturesPublishedSlug()
    {
        var nodeId = Guid.NewGuid();
        ArticleDTO Version(string slug, string culture, string segment, ContentVersionState state)
        {
            var a = Article(Guid.NewGuid(), slug: slug, nodeId: nodeId);
            a.Version.Culture = culture;
            a.Version.Segment = segment;
            a.Version.State = state;
            return a;
        }
        _store.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>()).Returns(new List<ArticleDTO>
        {
            Version("my-post", "", "", ContentVersionState.Published),
            Version("draft", "", "", ContentVersionState.Draft),
            Version("mon-article", "fr-ca", "", ContentVersionState.Published),
            Version("vip", "de", "vip", ContentVersionState.Published),
            Version("", "es", "", ContentVersionState.Published),
        });

        var slugs = await _reader.GetPublishedSlugsAsync(nodeId);

        Assert.That(slugs, Is.EqualTo(new Dictionary<string, string> { [""] = "my-post", ["fr-ca"] = "mon-article" }));
    }

    [Test]
    public async Task GetListAsync_ListNotVisible_ReturnsNull()
    {
        Assert.That(await _reader.GetListAsync(Guid.NewGuid(), null, null), Is.Null);
    }

    [Test]
    public async Task GetListAsync_FiltersToTheList_SortsAndCaps()
    {
        var listId = Guid.NewGuid();
        _listStore.GetAsync(listId, Arg.Any<CancellationToken>()).Returns(List(listId, "Blog"));
        var old = Article(listId, "B old", created: new DateTime(2020, 1, 1));
        var mid = Article(listId, "C mid", created: new DateTime(2021, 1, 1));
        var scheduled = Article(listId, "A scheduled", created: new DateTime(2019, 1, 1), published: new DateTime(2022, 1, 1));
        _articles.AddRange([old, mid, scheduled, Article(Guid.NewGuid(), "Other list")]);

        var newest = await _reader.GetListAsync(listId, null, null);
        var oldestTwo = await _reader.GetListAsync(listId, 2, ArticleSortOrder.Oldest);
        var byTitle = await _reader.GetListAsync(listId, 0, ArticleSortOrder.Title);

        Assert.Multiple(() =>
        {
            Assert.That(newest!.ArticleListId, Is.EqualTo(listId));
            Assert.That(newest.ArticleListTitle, Is.EqualTo("Blog"));
            Assert.That(newest.ArticleListSlug, Is.EqualTo("list"));
            // The publication date wins over the creation date.
            Assert.That(newest.Articles.Select(a => a.Title), Is.EqualTo(new[] { "A scheduled", "C mid", "B old" }));
            Assert.That(oldestTwo!.Articles.Select(a => a.Title), Is.EqualTo(new[] { "B old", "C mid" }));
            Assert.That(byTitle!.Articles.Select(a => a.Title), Is.EqualTo(new[] { "A scheduled", "B old", "C mid" }));
        });
    }

    [Test]
    public async Task GetListAsync_LeavesOutAHiddenArticle_BeforeItCaps()
    {
        var listId = Guid.NewGuid();
        _listStore.GetAsync(listId, Arg.Any<CancellationToken>()).Returns(List(listId, "Blog"));
        var hidden = Article(listId, "A");
        hidden.Version.Node.IsHidden = true;
        _articles.AddRange([hidden, Article(listId, "B"), Article(listId, "C")]);

        var first = await _reader.GetListAsync(listId, 1, ArticleSortOrder.Title);

        Assert.That(first!.Articles.Select(a => a.Title), Is.EqualTo(new[] { "B" }));
    }

    [Test]
    public async Task GetListAsync_NullTitleAndSlug_MapToEmpty()
    {
        var listId = Guid.NewGuid();
        var list = List(listId);
        list.Version.Title = null;
        list.Version.Slug = null;
        _listStore.GetAsync(listId, Arg.Any<CancellationToken>()).Returns(list);

        var vm = await _reader.GetListAsync(listId, null, null);

        Assert.Multiple(() =>
        {
            Assert.That(vm!.ArticleListTitle, Is.Empty);
            Assert.That(vm.ArticleListSlug, Is.Empty);
        });
    }

    // ─── admin index / upsert ─────────────────────────────────────────────────

    [Test]
    public async Task GetIndexViewModelAsync_Unfiltered_ListsEveryArticleWithItsListTitle()
    {
        var listA = Guid.NewGuid();
        var orphanList = Guid.NewGuid();
        _listStore.GetAllCurrentDraftsInChainAsync(Arg.Any<CancellationToken>()).Returns(new List<ArticleListDTO> { List(listA, "A") });
        _articles.AddRange([Article(listA, "in A"), Article(orphanList, "orphan")]);

        var vm = (ArticleIndexViewModel)await _admin.GetIndexViewModelAsync();

        Assert.Multiple(() =>
        {
            Assert.That(vm.SelectedListId, Is.Null);
            Assert.That(vm.SelectedListTitle, Is.Null);
            Assert.That(vm.ArticleLists.Single().Title, Is.EqualTo("A"));
            Assert.That(vm.Articles.Select(a => a.ArticleListTitle), Is.EqualTo(new[] { "A", "" }));
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_ListQuery_FiltersToThatList()
    {
        var listA = Guid.NewGuid();
        var listB = Guid.NewGuid();
        _listStore.GetAllCurrentDraftsInChainAsync(Arg.Any<CancellationToken>())
            .Returns(new List<ArticleListDTO> { List(listA, "A"), List(listB, "B") });
        _articles.AddRange([Article(listA, "in A"), Article(listB, "in B")]);

        var vm = (ArticleIndexViewModel)await ((IAdminCrudHandler)_admin)
            .GetIndexViewModelAsync(Query(ArticleAdminHandler.ListQueryKey, listB.ToString()));

        Assert.Multiple(() =>
        {
            Assert.That(vm.SelectedListId, Is.EqualTo(listB));
            Assert.That(vm.SelectedListTitle, Is.EqualTo("B"));
            Assert.That(vm.Articles.Select(a => a.Title), Is.EqualTo(new[] { "in B" }));
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_UnknownListQuery_FiltersWithNoTitle()
    {
        var unknown = Guid.NewGuid();
        _articles.Add(Article(Guid.NewGuid()));

        var vm = (ArticleIndexViewModel)await ((IAdminCrudHandler)_admin)
            .GetIndexViewModelAsync(Query("list", unknown.ToString()));

        Assert.Multiple(() =>
        {
            Assert.That(vm.SelectedListId, Is.EqualTo(unknown));
            Assert.That(vm.SelectedListTitle, Is.Null);
            Assert.That(vm.Articles, Is.Empty);
        });
    }

    [TestCase("not-a-guid")]
    [TestCase("00000000-0000-0000-0000-000000000000")]
    public async Task GetIndexViewModelAsync_InvalidOrEmptyListQuery_IsUnfiltered(string value)
    {
        _articles.Add(Article(Guid.NewGuid()));

        var vm = (ArticleIndexViewModel)await ((IAdminCrudHandler)_admin).GetIndexViewModelAsync(Query("list", value));

        Assert.Multiple(() =>
        {
            Assert.That(vm.SelectedListId, Is.Null);
            Assert.That(vm.Articles, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task GetUpsertViewModelAsync_Create_IsEmpty_TheListIsPreselectedByItsRelationQueryKey()
    {
        var listId = Guid.NewGuid();

        // ?list= filters the index only; a "New Article" link names the list as ?ArticleListId=, which the
        // admin controller applies to the new form (RelationPreselect).
        var withList = (ArticleUpsertViewModel?)await _model.GetUpsertViewModelAsync(null, Query("list", listId.ToString()));
        var withEmptyId = (ArticleUpsertViewModel?)await _model.GetUpsertViewModelAsync(Guid.Empty, QueryCollection.Empty);
        var preselected = (ArticleUpsertViewModel?)await _model.GetUpsertViewModelAsync(null, QueryCollection.Empty);
        RelationPreselect.Apply(preselected!, Query("ArticleListId", listId.ToString()));

        Assert.Multiple(() =>
        {
            Assert.That(withList!.ArticleListId, Is.EqualTo(Guid.Empty));
            Assert.That(withList.NodeId, Is.Null);
            Assert.That(withEmptyId!.ArticleListId, Is.EqualTo(Guid.Empty));
            Assert.That(preselected!.ArticleListId, Is.EqualTo(listId));
        });
    }

    [Test]
    public async Task GetUpsertViewModelAsync_Edit_FoundAndNotFound()
    {
        var listId = Guid.NewGuid();
        var article = Article(listId, version: 2);
        article.Version.State = ContentVersionState.Published;
        var nodeId = article.Version.Node.Id;
        _store.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>()).Returns(article);

        var vm = (ArticleUpsertViewModel?)await _model.GetUpsertViewModelAsync(nodeId, QueryCollection.Empty);

        Assert.Multiple(async () =>
        {
            Assert.That(vm!.NodeId, Is.EqualTo(nodeId));
            Assert.That(vm.ArticleListId, Is.EqualTo(listId));
            Assert.That(vm.ExpectedVersionNumber, Is.EqualTo(2));
            Assert.That(vm.IsPublished, Is.True);
            Assert.That(await _model.GetUpsertViewModelAsync(Guid.NewGuid(), QueryCollection.Empty), Is.Null);
        });
    }

    // ─── save ─────────────────────────────────────────────────────────────────

    [Test]
    public async Task SaveUpsertAsync_SavesADraftWithoutPublishing()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var nodeId = Guid.NewGuid();
        ArticleDTO? saved = null;
        _store.SaveDraftAsync(Arg.Do<ArticleDTO>(d => saved = d), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: nodeId));
        var vm = ValidUpsert(listId);

        var result = await _model.SaveUpsertAsync(vm);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.NodeId, Is.EqualTo(nodeId));
            Assert.That(vm.NodeId, Is.EqualTo(nodeId));
            Assert.That(saved!.Version.TargetOf(ArticleModel.ListRelation), Is.EqualTo(listId));
            await _store.DidNotReceive().PublishAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task SaveUpsertAsync_SanitizesRichTextBody()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        ArticleDTO? saved = null;
        _store.SaveDraftAsync(Arg.Do<ArticleDTO>(d => saved = d), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: Guid.NewGuid()));
        var vm = new ArticleUpsertViewModel
        {
            Title = "T",
            AuthorName = "a",
            ArticleListId = listId,
            Body = "<p onclick=\"alert(1)\">hello<script>alert(2)</script></p>"
        };

        var result = await _model.SaveUpsertAsync(vm);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(saved!.Body, Does.Not.Contain("<script>"));
            Assert.That(saved.Body, Does.Not.Contain("onclick"));
        });
    }

    [Test]
    public async Task SaveUpsertAsync_EmptyOrUnknownList_RejectedOnTheListField()
    {
        // The real relation binder: the [ContentRelation] on ArticleListId is what rejects these.
        var relations = Substitute.For<IContentRelations>();
        relations.GetNodesAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, RelationNode>());
        var model = new ArticleModel(_store, _mapper, new ContentWriteServices(_changeSetScope, new RelationBinder(relations), TestSupport.PassThroughDeletes()));

        var empty = await model.SaveUpsertAsync(ValidUpsert(Guid.Empty));
        var unknown = await model.SaveUpsertAsync(ValidUpsert(Guid.NewGuid()));

        Assert.Multiple(async () =>
        {
            Assert.That(empty.Success, Is.False);
            Assert.That(empty.ErrorField, Is.EqualTo(nameof(ArticleUpsertViewModel.ArticleListId)));
            Assert.That(empty.ErrorMessage, Is.EqualTo("Choose the article list this article belongs to."));
            Assert.That(unknown.Success, Is.False);
            Assert.That(unknown.ErrorField, Is.EqualTo(nameof(ArticleUpsertViewModel.ArticleListId)));
            await _store.DidNotReceive().SaveDraftAsync(Arg.Any<ArticleDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task SaveUpsertAsync_SlugUsedByAnotherArticle_RejectedOnTheSlugField()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        _articles.Add(Article(Guid.NewGuid(), slug: "my-post"));

        // Derived from the title ("My Post" -> "my-post") and given explicitly in another form.
        var derived = await _model.SaveUpsertAsync(ValidUpsert(listId));
        var explicitSlug = await _model.SaveUpsertAsync(ValidUpsert(listId, slug: "My Post"));

        Assert.Multiple(async () =>
        {
            Assert.That(derived.Success, Is.False);
            Assert.That(derived.ErrorField, Is.EqualTo(nameof(ArticleUpsertViewModel.Slug)));
            Assert.That(explicitSlug.ErrorField, Is.EqualTo(nameof(ArticleUpsertViewModel.Slug)));
            await _store.DidNotReceive().SaveDraftAsync(Arg.Any<ArticleDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
        });
    }

    /// <summary>
    /// A model whose store answers per write variant: <paramref name="drafts"/> holds each variant's current drafts,
    /// and the site enables "fr" beside its default culture.
    /// </summary>
    private ArticleModel CultureModel(ContentVariantScope scope, Dictionary<ContentVariant, List<ArticleDTO>> drafts)
    {
        List<ArticleDTO> In() => drafts.GetValueOrDefault(scope.Current) ?? [];
        _store.FindCurrentDraftsAsync(Arg.Any<Expression<Func<ArticleDTO, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(c => In().Where(c.Arg<Expression<Func<ArticleDTO, bool>>>().Compile()).ToList());
        _store.GetCurrentDraftAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(c => In().FirstOrDefault(a => a.Version.Node.Id == c.Arg<Guid>()));
        _store.SaveDraftAsync(Arg.Any<ArticleDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: Guid.NewGuid()));
        var sites = Substitute.For<ISiteContext>();
        sites.Cultures.Returns([new SiteCultureInfo("en", true, 0), new SiteCultureInfo("fr", false, 1)]);
        return new ArticleModel(_store, _mapper, new ContentWriteServices(_changeSetScope, TestSupport.AcceptingBinder(), TestSupport.PassThroughDeletes(),
                variantScope: scope, sites: sites));
    }

    private static readonly ContentVariant Fr = new("fr", string.Empty);

    private static ArticleDTO SlugOf(Guid nodeId, string slug) => Article(Guid.NewGuid(), slug: slug, nodeId: nodeId);

    [Test]
    public async Task SaveUpsertAsync_Translation_UntranslatedArticlesDefaultSlug_IsTaken()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var scope = new ContentVariantScope();
        var other = Guid.NewGuid();
        var model = CultureModel(scope, new() { [ContentVariant.Default] = [SlugOf(other, "my-post")] });

        using var _ = scope.Use(Fr);
        var result = await model.SaveUpsertAsync(ValidUpsert(listId));

        Assert.That(result.ErrorField, Is.EqualTo(nameof(ArticleUpsertViewModel.Slug)));
    }

    [Test]
    public async Task SaveUpsertAsync_Translation_ArticleTranslatedToAnotherSlug_FreesItsDefaultSlug()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var scope = new ContentVariantScope();
        var other = Guid.NewGuid();
        var model = CultureModel(scope, new()
        {
            [ContentVariant.Default] = [SlugOf(other, "my-post")],
            [Fr] = [SlugOf(other, "autre")]
        });

        using var _ = scope.Use(Fr);
        var result = await model.SaveUpsertAsync(ValidUpsert(listId));

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public async Task SaveUpsertAsync_Translation_AnotherTranslationsSlug_IsTaken()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var scope = new ContentVariantScope();
        var model = CultureModel(scope, new() { [Fr] = [SlugOf(Guid.NewGuid(), "my-post")] });

        using var _ = scope.Use(Fr);
        var result = await model.SaveUpsertAsync(ValidUpsert(listId));

        Assert.That(result.ErrorField, Is.EqualTo(nameof(ArticleUpsertViewModel.Slug)));
    }

    [Test]
    public async Task SaveUpsertAsync_DefaultLanguage_ClashesWithATranslatedSlugWhereTheItemIsUntranslated()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var scope = new ContentVariantScope();
        var saved = Guid.NewGuid();
        var model = CultureModel(scope, new()
        {
            [ContentVariant.Default] = [SlugOf(saved, "old")],
            [Fr] = [SlugOf(Guid.NewGuid(), "my-post")]
        });

        var result = await model.SaveUpsertAsync(ValidUpsert(listId, nodeId: saved));

        Assert.That(result.ErrorField, Is.EqualTo(nameof(ArticleUpsertViewModel.Slug)));
    }

    [Test]
    public async Task SaveUpsertAsync_DefaultLanguage_ItemTranslatedInACulture_IgnoresThatCulture()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var scope = new ContentVariantScope();
        var saved = Guid.NewGuid();
        var model = CultureModel(scope, new()
        {
            [ContentVariant.Default] = [SlugOf(saved, "old")],
            [Fr] = [SlugOf(saved, "ancien"), SlugOf(Guid.NewGuid(), "my-post")]
        });

        var result = await model.SaveUpsertAsync(ValidUpsert(listId, nodeId: saved));

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public async Task SaveUpsertAsync_DefaultLanguageCreate_ChecksEveryEnabledCulture()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var scope = new ContentVariantScope();
        var model = CultureModel(scope, new() { [Fr] = [SlugOf(Guid.NewGuid(), "my-post")] });

        var result = await model.SaveUpsertAsync(ValidUpsert(listId));

        Assert.That(result.ErrorField, Is.EqualTo(nameof(ArticleUpsertViewModel.Slug)));
    }

    [Test]
    public async Task SaveUpsertAsync_Translation_KeepsItsOwnDefaultSlug()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var scope = new ContentVariantScope();
        var saved = Guid.NewGuid();
        var model = CultureModel(scope, new() { [ContentVariant.Default] = [SlugOf(saved, "my-post")] });

        using var _ = scope.Use(Fr);
        var result = await model.SaveUpsertAsync(ValidUpsert(listId, nodeId: saved));

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public async Task SaveUpsertAsync_ArticleKeepsItsOwnSlug()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        var existing = Article(listId, slug: "my-post");
        _articles.Add(existing);
        _store.SaveDraftAsync(Arg.Any<ArticleDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(true, NodeId: existing.Version.Node.Id));

        var result = await _model.SaveUpsertAsync(ValidUpsert(listId, nodeId: existing.Version.Node.Id));

        Assert.That(result.Success, Is.True);
    }

    [Test]
    public async Task SaveUpsertAsync_StoreFailure_ReportsItsMessageOrADefault()
    {
        var listId = Guid.NewGuid();
        ListExists(listId);
        _store.SaveDraftAsync(Arg.Any<ArticleDTO>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new ContentWriteResult(false, ErrorMessage: "stale"), new ContentWriteResult(false));

        var withMessage = await _model.SaveUpsertAsync(ValidUpsert(listId, nodeId: Guid.NewGuid()));
        var withoutMessage = await _model.SaveUpsertAsync(ValidUpsert(listId, nodeId: Guid.NewGuid()));

        Assert.Multiple(() =>
        {
            Assert.That(withMessage.ErrorMessage, Is.EqualTo("stale"));
            Assert.That(withoutMessage.ErrorMessage, Does.StartWith("Unable to update article"));
        });
    }

    // ─── delete / history / api ───────────────────────────────────────────────

    [Test]
    public async Task DeleteAsync_HardDeletesTheNode()
    {
        var nodeId = Guid.NewGuid();
        _store.DeleteAsync(nodeId, false, Arg.Any<CancellationToken>()).Returns(true);

        Assert.That(await _model.DeleteAsync(nodeId), Is.True);
    }

    [Test]
    public async Task VersionHistory_BacksToTheArticlesPage()
    {
        var nodeId = Guid.NewGuid();
        _store.GetAllVersionsAsync(nodeId, Arg.Any<CancellationToken>())
            .Returns(new List<ArticleDTO> { Article(Guid.NewGuid(), nodeId: nodeId) });

        var vm = await _model.GetVersionHistoryViewModelAsync(nodeId);

        Assert.Multiple(() =>
        {
            Assert.That(vm!.ContentType, Is.EqualTo("articles"));
            Assert.That(vm.BackUrl, Is.EqualTo("/wadmin/articles"));
        });
    }

    [Test]
    public async Task DeleteVersionAsync_DelegatesToStore()
    {
        _store.DeleteVersionAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);

        Assert.That(await _model.DeleteVersionAsync(Guid.NewGuid()), Is.True);
    }

    [Test]
    public async Task GetRestoreVersionViewModelAsync_CarriesTheCurrentVersionNumber()
    {
        var nodeId = Guid.NewGuid();
        var historical = Article(Guid.NewGuid(), nodeId: nodeId, version: 1);
        _store.GetVersionAsync(historical.VersionId, Arg.Any<CancellationToken>()).Returns(historical);
        _store.GetCurrentDraftAsync(nodeId, Arg.Any<CancellationToken>()).Returns(Article(Guid.NewGuid(), nodeId: nodeId, version: 3));

        var vm = (ArticleUpsertViewModel?)await _model.GetRestoreVersionViewModelAsync(historical.VersionId);

        Assert.Multiple(async () =>
        {
            Assert.That(vm!.ExpectedVersionNumber, Is.EqualTo(3));
            Assert.That(await _model.GetRestoreVersionViewModelAsync(Guid.NewGuid()), Is.Null);
        });
    }

    [Test]
    public async Task GetApiListAsync_ReturnsIdAndTitle()
    {
        var article = Article(Guid.NewGuid(), "Hello");
        var untitled = Article(Guid.NewGuid());
        untitled.Version.Title = null;
        _articles.AddRange([article, untitled]);

        var items = (await _admin.GetApiListAsync()).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(items[0].ToString(), Does.Contain(article.Version.Node.Id.ToString()).And.Contain("Hello"));
            Assert.That(items[1].ToString(), Does.EndWith("title =  }"));
        });
    }

    [Test]
    public async Task GetIndexViewModelAsync_Query_PagesTheFilteredArticles()
    {
        var list = Guid.NewGuid();
        _articles.AddRange([Article(list, "1"), Article(list, "2"), Article(list, "3"), Article(Guid.NewGuid(), "other")]);
        var query = new QueryCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
        {
            [ArticleAdminHandler.ListQueryKey] = list.ToString(), ["skip"] = "2", ["take"] = "2",
        });

        var vm = (ArticleIndexViewModel)await _admin.GetIndexViewModelAsync(query);

        Assert.Multiple(() =>
        {
            Assert.That(vm.Articles.Select(a => a.Title), Is.EqualTo(new[] { "3" }));
            Assert.That((vm.Paging.Total, vm.Paging.Skip, vm.Paging.HasPrevious), Is.EqualTo((3, 2, true)));
        });
    }
}
