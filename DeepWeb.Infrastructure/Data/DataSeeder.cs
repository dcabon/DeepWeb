using DeepWeb.Core.Entities;

namespace DeepWeb.Infrastructure.Data;

/// <summary>
/// Minimalne dane startowe frameworka. Treść (kategorie, tagi, artykuły) i tożsamość serwisu
/// (nazwa, logo, SEO) ustawia administrator — tożsamość w kreatorze /setup.
/// </summary>
public static class DataSeeder
{
    public static void Seed(AppDbContext context)
    {
        EnsureSiteSettings(context);
        EnsureDefaultCategory(context);
        EnsureBuiltInThemes(context);
    }

    private static readonly Theme[] BuiltInThemes =
    [
        new()
        {
            Key = "classic", Name = "Klasyczny", Description = "Bordowy akcent, jasne tło — wygląd bazowy.",
            LightVariablesJson = """{"--accent":"#8b2c2a","--accent-hover":"#a33633"}""",
            DarkVariablesJson = """{"--accent":"#b03a36","--accent-hover":"#c84642"}"""
        },
        new()
        {
            Key = "ocean", Name = "Ocean", Description = "Chłodny niebieski akcent.",
            LightVariablesJson = """{"--accent":"#1d4ed8","--accent-hover":"#2563eb","--border-dark":"#0f1e3d"}""",
            DarkVariablesJson = """{"--accent":"#3b82f6","--accent-hover":"#60a5fa","--bg-primary":"#050a14","--bg-secondary":"#0b1322"}"""
        },
        new()
        {
            Key = "forest", Name = "Las", Description = "Zielony akcent, ciepłe szarości.",
            LightVariablesJson = """{"--accent":"#2f6b3a","--accent-hover":"#3a8247","--bg-secondary":"#f4f6f1","--border-dark":"#14241a"}""",
            DarkVariablesJson = """{"--accent":"#4caf62","--accent-hover":"#66c27a","--bg-primary":"#060906","--bg-secondary":"#0d130e"}"""
        }
    ];

    private static void EnsureBuiltInThemes(AppDbContext context)
    {
        var existingKeys = context.Themes.Select(t => t.Key).ToHashSet();
        var missing = BuiltInThemes.Where(t => !existingKeys.Contains(t.Key)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        context.Themes.AddRange(missing.Select(t => new Theme
        {
            Key = t.Key,
            Name = t.Name,
            Description = t.Description,
            Author = "DeepWeb",
            LightVariablesJson = t.LightVariablesJson,
            DarkVariablesJson = t.DarkVariablesJson,
            Source = ThemeSource.BuiltIn
        }));
        context.SaveChanges();
    }

    private static void EnsureSiteSettings(AppDbContext context)
    {
        if (context.SiteSettings.Any())
        {
            return;
        }

        context.SiteSettings.Add(new SiteSettings());
        context.SaveChanges();
    }

    // Artykuł wymaga kategorii, więc świeża instalacja dostaje jedną, którą można potem przemianować.
    private static void EnsureDefaultCategory(AppDbContext context)
    {
        if (context.Categories.Any())
        {
            return;
        }

        context.Categories.Add(new Category { Name = "Ogólne", Slug = "ogolne", Description = "Kategoria domyślna" });
        context.SaveChanges();
    }
}
