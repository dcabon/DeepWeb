using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using DeepWeb.Web.Modules.Themes;
using DeepWeb.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Web.Pages.Admin.Themes;

[RequestFormLimits(MultipartBodyLengthLimit = ThemePackageService.MaxPackageBytes + 64 * 1024)]
[RequestSizeLimit(ThemePackageService.MaxPackageBytes + 64 * 1024)]
public class IndexModel(AppDbContext context, ThemePackageService packages, ISiteSettingsProvider siteSettings) : PageModel
{
    public List<Theme> Themes { get; private set; } = [];
    public string? ActiveThemeKey { get; private set; }

    [TempData] public string? StatusMessage { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        Themes = await context.Themes.AsNoTracking().OrderBy(t => t.Source).ThenBy(t => t.Name).ToListAsync();
        ActiveThemeKey = (await siteSettings.GetAsync()).ActiveThemeKey;
    }

    public async Task<IActionResult> OnPostInstallAsync(IFormFile? package)
    {
        if (package is not { Length: > 0 } || !package.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ErrorMessage = "Wybierz paczkę motywu w formacie .zip.";
            return RedirectToPage();
        }

        try
        {
            await using var stream = package.OpenReadStream();
            var (theme, updated) = await packages.InstallAsync(stream, HttpContext.RequestAborted);
            siteSettings.Invalidate();
            StatusMessage = updated
                ? $"Zaktualizowano motyw „{theme.Name}” do wersji {theme.Version}."
                : $"Zainstalowano motyw „{theme.Name}” {theme.Version}.";
        }
        catch (ThemePackageException ex)
        {
            ErrorMessage = "Nie zainstalowano paczki: " + ex.Message;
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostActivateAsync(string? key)
    {
        if (key != null && !await context.Themes.AnyAsync(t => t.Key == key))
        {
            return NotFound();
        }

        var settings = await context.SiteSettings.OrderBy(s => s.Id).FirstAsync();
        settings.ActiveThemeKey = key;
        await context.SaveChangesAsync();
        siteSettings.Invalidate();
        StatusMessage = key == null ? "Włączono style bazowe." : "Motyw aktywowany.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDuplicateAsync(int id)
    {
        var source = await context.Themes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (source == null)
        {
            return NotFound();
        }

        var key = await UniqueKeyAsync(source.Key + "-kopia");
        context.Themes.Add(new Theme
        {
            Key = key,
            Name = source.Name + " (kopia)",
            Version = "1.0.0",
            Author = source.Author,
            Description = source.Description,
            LightVariablesJson = source.LightVariablesJson,
            DarkVariablesJson = source.DarkVariablesJson,
            Source = ThemeSource.Creator
        });
        await context.SaveChangesAsync();
        var copy = await context.Themes.FirstAsync(t => t.Key == key);
        return Redirect($"/admin/themes/edit/{copy.Id}");
    }

    public async Task<IActionResult> OnGetExportAsync(int id)
    {
        var theme = await context.Themes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (theme == null)
        {
            return NotFound();
        }

        return File(packages.Export(theme), "application/zip", $"{theme.Key}-{theme.Version}.zip");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var theme = await context.Themes.FirstOrDefaultAsync(t => t.Id == id);
        if (theme == null)
        {
            return NotFound();
        }

        if (theme.Source == ThemeSource.BuiltIn)
        {
            ErrorMessage = "Motywów wbudowanych nie można usunąć.";
            return RedirectToPage();
        }

        var settings = await context.SiteSettings.OrderBy(s => s.Id).FirstAsync();
        if (settings.ActiveThemeKey == theme.Key)
        {
            ErrorMessage = "Nie można usunąć aktywnego motywu — najpierw aktywuj inny.";
            return RedirectToPage();
        }

        context.Themes.Remove(theme);
        await context.SaveChangesAsync();
        packages.DeleteFiles(theme);
        StatusMessage = $"Usunięto motyw „{theme.Name}”.";
        return RedirectToPage();
    }

    private async Task<string> UniqueKeyAsync(string baseKey)
    {
        baseKey = baseKey.Length > 52 ? baseKey[..52] : baseKey;
        var key = baseKey;
        for (var i = 2; await context.Themes.AnyAsync(t => t.Key == key); i++)
        {
            key = $"{baseKey}-{i}";
        }

        return key;
    }
}
