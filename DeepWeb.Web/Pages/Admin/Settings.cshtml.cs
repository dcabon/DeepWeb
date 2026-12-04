using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using DeepWeb.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace DeepWeb.Web.Pages.Admin;

public class SettingsModel : PageModel
{
    private readonly AppDbContext _context;
    private readonly SiteAssetStorage _assets;
    private readonly ISiteSettingsProvider _siteSettings;

    public SettingsModel(AppDbContext context, SiteAssetStorage assets, ISiteSettingsProvider siteSettings)
    {
        _context = context;
        _assets = assets;
        _siteSettings = siteSettings;
    }

    [BindProperty]
    public SettingsInputModel Input { get; set; } = new();

    [BindProperty]
    public IFormFile? FaviconFile { get; set; }

    [BindProperty]
    public IFormFile? LogoFile { get; set; }

    [BindProperty]
    public bool RemoveLogo { get; set; }

    public string CurrentFaviconPath { get; set; } = "/favicon.ico";
    public string? CurrentLogoPath { get; set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync()
    {
        var settings = await LoadSettingsAsync();
        Input = SettingsInputModel.From(settings);
        ShowCurrentFiles(settings);
    }

    public async Task<IActionResult> OnPostAsync()
    {
        ValidateUpload(FaviconFile, nameof(FaviconFile), SiteAssetStorage.FaviconExtensions);
        ValidateUpload(LogoFile, nameof(LogoFile), SiteAssetStorage.LogoExtensions);

        var settings = await LoadSettingsAsync();
        if (!ModelState.IsValid)
        {
            ShowCurrentFiles(settings);
            return Page();
        }

        Input.ApplyTo(settings);

        if (FaviconFile is { Length: > 0 })
        {
            settings.FaviconPath = await _assets.SaveAsync(FaviconFile, "favicons", settings.FaviconPath);
        }

        if (LogoFile is { Length: > 0 })
        {
            settings.LogoPath = await _assets.SaveAsync(LogoFile, "logos", settings.LogoPath);
        }
        else if (RemoveLogo)
        {
            settings.LogoPath = null;
        }

        await _context.SaveChangesAsync();
        _siteSettings.Invalidate();

        StatusMessage = "Ustawienia zapisane.";
        return RedirectToPage();
    }

    private async Task<SiteSettings> LoadSettingsAsync()
    {
        var settings = await _context.SiteSettings.OrderBy(s => s.Id).FirstOrDefaultAsync();
        if (settings == null)
        {
            settings = new SiteSettings();
            _context.SiteSettings.Add(settings);
        }

        return settings;
    }

    private void ShowCurrentFiles(SiteSettings settings)
    {
        CurrentFaviconPath = string.IsNullOrWhiteSpace(settings.FaviconPath) ? "/favicon.ico" : settings.FaviconPath;
        CurrentLogoPath = settings.LogoPath;
    }

    private void ValidateUpload(IFormFile? file, string field, IReadOnlyList<string> extensions)
    {
        if (file is { Length: > 0 } && SiteAssetStorage.Validate(file, extensions) is { } error)
        {
            ModelState.AddModelError(field, error);
        }
    }

    public class SettingsInputModel
    {
        [Required(ErrorMessage = "Podaj nazwę serwisu.")]
        [StringLength(120)]
        public string SiteTitle { get; set; } = string.Empty;

        [Required(ErrorMessage = "Podaj opis SEO.")]
        [StringLength(320)]
        public string SeoDescription { get; set; } = string.Empty;

        [Required(ErrorMessage = "Podaj słowa kluczowe.")]
        [StringLength(320)]
        public string SeoKeywords { get; set; } = string.Empty;

        [Required(ErrorMessage = "Podaj nagłówek strony głównej.")]
        [StringLength(120)]
        public string HomePageH1 { get; set; } = string.Empty;

        [Required(ErrorMessage = "Podaj podtytuł strony głównej.")]
        [StringLength(220)]
        public string HomePageSubtitle { get; set; } = string.Empty;

        public static SettingsInputModel From(SiteSettings settings) => new()
        {
            SiteTitle = settings.SiteTitle,
            SeoDescription = settings.SeoDescription,
            SeoKeywords = settings.SeoKeywords,
            HomePageH1 = settings.HomePageH1,
            HomePageSubtitle = settings.HomePageSubtitle
        };

        public void ApplyTo(SiteSettings settings)
        {
            settings.SiteTitle = SiteTitle.Trim();
            settings.SeoDescription = SeoDescription.Trim();
            settings.SeoKeywords = SeoKeywords.Trim();
            settings.HomePageH1 = HomePageH1.Trim();
            settings.HomePageSubtitle = HomePageSubtitle.Trim();
        }
    }
}
