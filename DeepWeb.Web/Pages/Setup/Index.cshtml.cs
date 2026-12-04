using System.ComponentModel.DataAnnotations;
using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using DeepWeb.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Web.Pages.Setup;

/// <summary>
/// Kreator pierwszego uruchomienia: 1. nazwa → 2. wygląd (logo, favicon, motyw) → 3. SEO → 4. podsumowanie.
/// Każdy krok zapisuje się od razu, więc przerwany kreator można dokończyć później.
/// </summary>
public class IndexModel(AppDbContext context, SiteAssetStorage assets, ISiteSettingsProvider siteSettings) : PageModel
{
    public const int LastStep = 4;

    public static readonly IReadOnlyList<string> StepNames = ["Nazwa", "Wygląd", "SEO", "Podsumowanie"];

    public int CurrentStep { get; private set; } = 1;
    public SiteSettings Settings { get; private set; } = new();
    public List<Theme> Themes { get; private set; } = [];

    public NameInput Name { get; set; } = new();
    public SeoInput Seo { get; set; } = new();
    public string? SelectedThemeKey { get; set; }

    public async Task<IActionResult> OnGetAsync(int? step)
    {
        await LoadAsync(step);
        return Page();
    }

    public async Task<IActionResult> OnPostNameAsync(NameInput name)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(1);
            Name = name;
            return Page();
        }

        var settings = await TrackedSettingsAsync();
        settings.SiteTitle = name.SiteTitle.Trim();
        settings.HomePageH1 = string.IsNullOrWhiteSpace(name.HomePageH1) ? settings.SiteTitle : name.HomePageH1.Trim();
        settings.HomePageSubtitle = name.HomePageSubtitle.Trim();
        await SaveAsync();
        return RedirectToStep(2);
    }

    public async Task<IActionResult> OnPostAppearanceAsync(IFormFile? logoFile, IFormFile? faviconFile, string? themeKey)
    {
        if (logoFile is { Length: > 0 } && SiteAssetStorage.Validate(logoFile, SiteAssetStorage.LogoExtensions) is { } logoError)
        {
            ModelState.AddModelError("logoFile", "Logo: " + logoError);
        }

        if (faviconFile is { Length: > 0 } &&
            SiteAssetStorage.Validate(faviconFile, SiteAssetStorage.FaviconExtensions) is { } faviconError)
        {
            ModelState.AddModelError("faviconFile", "Favicon: " + faviconError);
        }

        if (!string.IsNullOrEmpty(themeKey) && !await context.Themes.AnyAsync(t => t.Key == themeKey))
        {
            ModelState.AddModelError("themeKey", "Wybrany motyw nie istnieje.");
        }

        if (!ModelState.IsValid)
        {
            await LoadAsync(2);
            SelectedThemeKey = themeKey;
            return Page();
        }

        var settings = await TrackedSettingsAsync();
        if (logoFile is { Length: > 0 })
        {
            settings.LogoPath = await assets.SaveAsync(logoFile, "logos", settings.LogoPath);
        }

        if (faviconFile is { Length: > 0 })
        {
            settings.FaviconPath = await assets.SaveAsync(faviconFile, "favicons", settings.FaviconPath);
        }

        settings.ActiveThemeKey = string.IsNullOrEmpty(themeKey) ? null : themeKey;
        await SaveAsync();
        return RedirectToStep(3);
    }

    public async Task<IActionResult> OnPostSeoAsync(SeoInput seo)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync(3);
            Seo = seo;
            return Page();
        }

        var settings = await TrackedSettingsAsync();
        settings.SeoDescription = seo.SeoDescription.Trim();
        settings.SeoKeywords = seo.SeoKeywords.Trim();
        await SaveAsync();
        return RedirectToStep(4);
    }

    public async Task<IActionResult> OnPostFinishAsync()
    {
        var settings = await TrackedSettingsAsync();
        if (!settings.IsSetupCompleted)
        {
            settings.IsSetupCompleted = true;
            settings.SetupCompletedAt = DateTime.UtcNow;
            await SaveAsync();
            DataSeeder.SeedExampleContent(context);
        }

        await SaveAsync();
        return Redirect("/");
    }

    private async Task LoadAsync(int? step)
    {
        CurrentStep = Math.Clamp(step ?? 1, 1, LastStep);
        Settings = await context.SiteSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync() ?? new SiteSettings();
        Themes = await context.Themes.AsNoTracking().OrderBy(t => t.Source).ThenBy(t => t.Name).ToListAsync();
        Name = new NameInput
        {
            SiteTitle = Settings.SiteTitle,
            HomePageH1 = Settings.HomePageH1,
            HomePageSubtitle = Settings.HomePageSubtitle
        };
        Seo = new SeoInput { SeoDescription = Settings.SeoDescription, SeoKeywords = Settings.SeoKeywords };
        SelectedThemeKey = Settings.ActiveThemeKey;
    }

    private async Task<SiteSettings> TrackedSettingsAsync()
    {
        var settings = await context.SiteSettings.OrderBy(s => s.Id).FirstOrDefaultAsync();
        if (settings == null)
        {
            settings = new SiteSettings();
            context.SiteSettings.Add(settings);
        }

        return settings;
    }

    private async Task SaveAsync()
    {
        await context.SaveChangesAsync();
        siteSettings.Invalidate();
    }

    private RedirectResult RedirectToStep(int step) => Redirect($"/setup/{step}");

    public class NameInput
    {
        [Required(ErrorMessage = "Podaj nazwę serwisu.")]
        [StringLength(120)]
        public string SiteTitle { get; set; } = string.Empty;

        [StringLength(120)]
        public string? HomePageH1 { get; set; }

        [Required(ErrorMessage = "Podaj krótki opis (podtytuł) serwisu.")]
        [StringLength(220)]
        public string HomePageSubtitle { get; set; } = string.Empty;
    }

    public class SeoInput
    {
        [Required(ErrorMessage = "Podaj opis dla wyszukiwarek.")]
        [StringLength(320, MinimumLength = 20, ErrorMessage = "Opis SEO powinien mieć 20–320 znaków.")]
        public string SeoDescription { get; set; } = string.Empty;

        [Required(ErrorMessage = "Podaj słowa kluczowe.")]
        [StringLength(320)]
        public string SeoKeywords { get; set; } = string.Empty;
    }
}
