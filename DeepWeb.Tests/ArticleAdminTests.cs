using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Tests;

/// <summary>Przycisk „+ Nowy artykuł” w /admin/articles: tworzenie i edycja przez handler JSON.</summary>
public class ArticleAdminTests(DeepWebFactory factory) : IClassFixture<DeepWebFactory>
{
    private async Task<(HttpClient Admin, string Token, int CategoryId)> PrepareAsync()
    {
        var admin = await factory.CreateAdminClientAsync();
        var token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/admin/articles");
        var categoryId = await factory.WithDbAsync(db => db.Categories.Select(c => c.Id).FirstAsync());
        return (admin, token, categoryId);
    }

    private static FormUrlEncodedContent ArticleForm(string token, int categoryId, string title, string summary = "",
        string tags = "", string imageUrl = "", string id = "") =>
        SecurityTests.Form(token, ("id", id), ("title", title), ("summary", summary), ("content", "<p>Treść</p>"),
            ("categoryId", categoryId.ToString()), ("tags", tags), ("sourceName", ""), ("sourceUrl", ""),
            ("imageUrl", imageUrl), ("isPublished", "true"));

    private static async Task<string> SlugOf(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("slug").GetString()!;
    }

    [Fact]
    public async Task Creates_article_with_empty_summary_relative_image_and_duplicate_tags()
    {
        var (admin, token, categoryId) = await PrepareAsync();

        var slug = await SlugOf(await admin.PostAsync("/admin/articles?handler=Create",
            ArticleForm(token, categoryId, "Bez streszczenia", tags: "Poradnik, poradnik, ✨", imageUrl: "/images/example-article.svg")));

        var article = await factory.WithDbAsync(db => db.Articles.Include(a => a.ArticleTags).SingleAsync(a => a.Slug == slug));
        Assert.Equal(string.Empty, article.Summary);
        Assert.Equal("/images/example-article.svg", article.ImageUrl);
        Assert.Single(article.ArticleTags);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateHttpsClient().GetAsync($"/artykul/{slug}")).StatusCode);
    }

    [Fact]
    public async Task Same_title_gets_a_unique_address_instead_of_an_error()
    {
        var (admin, token, categoryId) = await PrepareAsync();

        var first = await SlugOf(await admin.PostAsync("/admin/articles?handler=Create", ArticleForm(token, categoryId, "Ten sam tytuł")));
        var second = await SlugOf(await admin.PostAsync("/admin/articles?handler=Create", ArticleForm(token, categoryId, "Ten sam tytuł")));

        Assert.Equal("ten-sam-tytul", first);
        Assert.Equal("ten-sam-tytul-2", second);
    }

    [Fact]
    public async Task Missing_title_or_category_returns_a_readable_error()
    {
        var (admin, token, categoryId) = await PrepareAsync();

        var noTitle = await admin.PostAsync("/admin/articles?handler=Create", ArticleForm(token, categoryId, "  "));
        Assert.Equal(HttpStatusCode.BadRequest, noTitle.StatusCode);
        Assert.Contains("Podaj tytuł", await noTitle.Content.ReadAsStringAsync());

        var noCategory = await admin.PostAsync("/admin/articles?handler=Create", ArticleForm(token, 999_999, "Bez kategorii"));
        Assert.Equal(HttpStatusCode.BadRequest, noCategory.StatusCode);
    }

    [Fact]
    public async Task Editing_keeps_the_address_and_tags_when_the_title_is_unchanged()
    {
        var (admin, token, categoryId) = await PrepareAsync();
        var slug = await SlugOf(await admin.PostAsync("/admin/articles?handler=Create",
            ArticleForm(token, categoryId, "Do edycji", tags: "jeden, dwa")));
        var id = await factory.WithDbAsync(db => db.Articles.Where(a => a.Slug == slug).Select(a => a.Id).SingleAsync());

        var edited = await SlugOf(await admin.PostAsync("/admin/articles?handler=Edit",
            ArticleForm(token, categoryId, "Do edycji", summary: "Nowe streszczenie", tags: "jeden, dwa", id: id.ToString())));

        Assert.Equal(slug, edited);
        Assert.Equal(2, await factory.WithDbAsync(db => db.ArticleTags.CountAsync(t => t.ArticleId == id)));
    }

    [Fact]
    public async Task Editor_script_is_served_locally()
    {
        var admin = (await PrepareAsync()).Admin;
        var html = await admin.GetStringAsync("/admin/articles");
        Assert.Contains("/lib/quill/quill.min.js", html);
        Assert.DoesNotContain("cdn.quilljs.com", html);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/lib/quill/quill.min.js")).StatusCode);
    }
}
