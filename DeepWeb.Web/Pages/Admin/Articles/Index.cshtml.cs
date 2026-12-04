using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace DeepWeb.Web.Pages.Admin.Articles;

[Authorize(AuthenticationSchemes = "AdminCookie")]
public class IndexModel : PageModel
{
    private readonly AppDbContext _context;

    public IndexModel(AppDbContext context)
    {
        _context = context;
    }

    public List<Article> Articles { get; set; } = new();
    public List<Category> Categories { get; set; } = new();

    public async Task OnGetAsync()
    {
        Articles = await _context.Articles
            .Include(a => a.Category)
            .Include(a => a.ArticleTags)
            .ThenInclude(at => at.Tag)
            .Where(a => a.IsActive)
            .OrderByDescending(a => a.PublishedAt)
            .ToListAsync();

        Categories = await _context.Categories.OrderBy(c => c.Name).ToListAsync();
    }

    public async Task<IActionResult> OnGetArticleAsync(int id)
    {
        var article = await _context.Articles
            .Include(a => a.ArticleTags)
            .ThenInclude(at => at.Tag)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (article == null)
            return NotFound();

        var tags = string.Join(", ", article.ArticleTags.Select(at => at.Tag.Name));

        return new JsonResult(new
        {
            id = article.Id,
            title = article.Title,
            summary = article.Summary,
            content = article.Content,
            categoryId = article.CategoryId,
            tags = tags,
            sourceName = article.SourceName,
            sourceUrl = article.SourceUrl,
            imageUrl = article.ImageUrl,
            isPublished = article.IsPublished
        });
    }

    public async Task<IActionResult> OnPostCreateAsync(string? title, string? summary, string? content,
        int categoryId, string? tags, string? sourceName, string? sourceUrl, string? imageUrl, bool isPublished = false)
    {
        if (await ValidateAsync(title, categoryId) is { } error)
            return error;

        var now = DateTime.UtcNow;
        var article = new Article
        {
            Title = title!.Trim(),
            Slug = await UniqueSlugAsync(title, excludeId: null),
            Summary = summary?.Trim() ?? string.Empty,
            Content = content ?? string.Empty,
            CategoryId = categoryId,
            SourceName = NullIfEmpty(sourceName),
            SourceUrl = NullIfEmpty(sourceUrl),
            ImageUrl = NullIfEmpty(imageUrl),
            IsPublished = isPublished,
            IsActive = true,
            PublishedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.Articles.Add(article);
        await _context.SaveChangesAsync();

        await UpdateArticleTags(article.Id, tags);

        return new JsonResult(new { success = true, id = article.Id, slug = article.Slug });
    }

    public async Task<IActionResult> OnPostEditAsync(int id, string? title, string? summary, string? content,
        int categoryId, string? tags, string? sourceName, string? sourceUrl, string? imageUrl, bool isPublished = false)
    {
        var article = await _context.Articles.FindAsync(id);
        if (article == null)
            return NotFound();

        if (await ValidateAsync(title, categoryId) is { } error)
            return error;

        // Adres artykułu zmienia się tylko razem z tytułem, żeby zapis bez zmian nie psuł linków.
        if (!string.Equals(article.Title, title!.Trim(), StringComparison.Ordinal))
        {
            article.Slug = await UniqueSlugAsync(title, excludeId: id);
        }

        article.Title = title.Trim();
        article.Summary = summary?.Trim() ?? string.Empty;
        article.Content = content ?? string.Empty;
        article.CategoryId = categoryId;
        article.SourceName = NullIfEmpty(sourceName);
        article.SourceUrl = NullIfEmpty(sourceUrl);
        article.ImageUrl = NullIfEmpty(imageUrl);
        article.IsPublished = isPublished;
        article.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        await UpdateArticleTags(id, tags);

        return new JsonResult(new { success = true, id = article.Id, slug = article.Slug });
    }

    private async Task<IActionResult?> ValidateAsync(string? title, int categoryId)
    {
        if (string.IsNullOrWhiteSpace(title))
            return BadRequest(new { error = "Podaj tytuł artykułu." });
        if (title.Trim().Length > 300)
            return BadRequest(new { error = "Tytuł może mieć najwyżej 300 znaków." });
        if (!await _context.Categories.AnyAsync(c => c.Id == categoryId))
            return BadRequest(new { error = "Wybierz kategorię. Jeśli lista jest pusta, najpierw dodaj kategorię." });
        return null;
    }

    // Slug jest unikalny w bazie: ten sam tytuł dostaje końcówkę -2, -3, ...
    private async Task<string> UniqueSlugAsync(string title, int? excludeId)
    {
        var baseSlug = GenerateSlug(title);
        if (string.IsNullOrEmpty(baseSlug))
            baseSlug = "artykul";
        if (baseSlug.Length > 180)
            baseSlug = baseSlug[..180].Trim('-');

        var slug = baseSlug;
        for (var i = 2; await _context.Articles.AnyAsync(a => a.Slug == slug && a.Id != excludeId); i++)
        {
            slug = $"{baseSlug}-{i}";
        }

        return slug;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var article = await _context.Articles.FindAsync(id);
        if (article == null)
            return NotFound();

        article.IsActive = false;
        await _context.SaveChangesAsync();

        return new JsonResult(new { success = true });
    }

    public async Task<IActionResult> OnPostToggleFeaturedAsync(int id)
    {
        var article = await _context.Articles.FindAsync(id);
        if (article == null)
            return NotFound();

        // Jeśli włączamy wyróżnienie, wyłącz inne
        if (!article.IsFeaturedInGrid)
        {
            var otherFeatured = await _context.Articles
                .Where(a => a.IsFeaturedInGrid && a.Id != id)
                .ToListAsync();
            foreach (var a in otherFeatured)
            {
                a.IsFeaturedInGrid = false;
            }
        }

        article.IsFeaturedInGrid = !article.IsFeaturedInGrid;
        await _context.SaveChangesAsync();

        return RedirectToPage();
    }

    private async Task UpdateArticleTags(int articleId, string? tagsString)
    {
        // Remove existing tags
        var existingTags = await _context.ArticleTags.Where(at => at.ArticleId == articleId).ToListAsync();
        _context.ArticleTags.RemoveRange(existingTags);
        // Zapis od razu: ponowne dodanie tego samego tagu w tym samym kontekście kolidowałoby z usuwanym wpisem.
        await _context.SaveChangesAsync();

        if (string.IsNullOrWhiteSpace(tagsString))
            return;

        var usedTagIds = new HashSet<int>();

        var tagNames = tagsString.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .Where(t => !string.IsNullOrEmpty(t))
            .Distinct();

        foreach (var tagName in tagNames)
        {
            var slug = GenerateSlug(tagName);
            if (string.IsNullOrEmpty(slug) || slug.Length > 50)
                continue;
            var tag = await _context.Tags.FirstOrDefaultAsync(t => t.Slug == slug);

            if (tag == null)
            {
                tag = new Tag { Name = tagName, Slug = slug };
                _context.Tags.Add(tag);
                await _context.SaveChangesAsync();
            }

            if (usedTagIds.Add(tag.Id))
                _context.ArticleTags.Add(new ArticleTag { ArticleId = articleId, TagId = tag.Id });
        }

        await _context.SaveChangesAsync();
    }

    private string GenerateSlug(string text)
    {
        var slug = text.ToLower()
            .Replace("ą", "a").Replace("ć", "c").Replace("ę", "e")
            .Replace("ł", "l").Replace("ń", "n").Replace("ó", "o")
            .Replace("ś", "s").Replace("ź", "z").Replace("ż", "z");

        slug = Regex.Replace(slug, @"[^a-z0-9\s-]", "");
        slug = Regex.Replace(slug, @"\s+", "-");
        slug = slug.Trim('-');

        return slug;
    }
}
