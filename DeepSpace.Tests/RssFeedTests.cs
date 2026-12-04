using System.Net;
using System.Xml.Linq;
using DeepSpace.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace DeepSpace.Tests;

public class RssFeedTests : IClassFixture<DeepSpaceFactory>
{
    private readonly DeepSpaceFactory _factory;

    public RssFeedTests(DeepSpaceFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Feed_lists_only_published_articles_newest_first()
    {
        await _factory.WithDbAsync(async db =>
        {
            var categoryId = await db.Categories.Select(c => c.Id).FirstAsync();
            Article Create(string slug, DateTime publishedAt, bool isPublished, bool isActive = true) => new()
            {
                Title = $"RSS <{slug}> & spółka",
                Slug = slug,
                Summary = "Streszczenie",
                Content = "<p>treść</p>",
                CategoryId = categoryId,
                PublishedAt = publishedAt,
                IsPublished = isPublished,
                IsActive = isActive
            };

            db.Articles.AddRange(
                Create("rss-starszy", new DateTime(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc), true),
                Create("rss-nowszy", new DateTime(2030, 1, 2, 12, 0, 0, DateTimeKind.Utc), true),
                Create("rss-szkic", new DateTime(2030, 1, 3, 12, 0, 0, DateTimeKind.Utc), false),
                Create("rss-usuniety", new DateTime(2030, 1, 4, 12, 0, 0, DateTimeKind.Utc), true, isActive: false));
            return await db.SaveChangesAsync();
        });
        var client = _factory.CreateHttpsClient();

        var response = await client.GetAsync("/rss.xml");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/rss+xml", response.Content.Headers.ContentType!.MediaType);

        var channel = XDocument.Parse(await response.Content.ReadAsStringAsync()).Root!.Element("channel")!;
        Assert.Equal("https://deepspace.test/", channel.Element("link")!.Value);

        var links = channel.Elements("item").Select(i => i.Element("link")!.Value).ToList();
        Assert.Equal("https://deepspace.test/artykul/rss-nowszy", links[0]);
        Assert.Equal("https://deepspace.test/artykul/rss-starszy", links[1]);
        Assert.DoesNotContain(links, l => l.Contains("rss-szkic") || l.Contains("rss-usuniety"));

        var newest = channel.Elements("item").First();
        Assert.Equal("RSS <rss-nowszy> & spółka", newest.Element("title")!.Value);
        Assert.Equal("Wed, 02 Jan 2030 12:00:00 GMT", newest.Element("pubDate")!.Value);
    }

    [Fact]
    public async Task Pages_advertise_the_feed_for_autodiscovery()
    {
        var html = await _factory.CreateHttpsClient().GetStringAsync("/");

        Assert.Contains("type=\"application/rss+xml\"", html);
        Assert.Contains("href=\"/rss.xml\"", html);
    }
}
