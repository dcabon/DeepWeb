using System.ComponentModel.DataAnnotations;
using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using DeepWeb.Web.Modules.Themes;
using DeepWeb.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Web.Pages.Admin.Themes;

/// <summary>Kreator motywu: kolory trybu jasnego i ciemnego z podglądem na żywo.</summary>
public class EditModel(AppDbContext context, ISiteSettingsProvider siteSettings) : PageModel
{
    [BindProperty] public ThemeInput Input { get; set; } = new();

    /// <summary>Kolory z listy <see cref="ThemeVariables.Editable"/>; puste pole = wartość bazowa.</summary>
    [BindProperty] public Dictionary<string, string?> Light { get; set; } = new();

    [BindProperty] public Dictionary<string, string?> Dark { get; set; } = new();

    /// <summary>Pozostałe zmienne w formacie "--nazwa: wartość", po jednej w linii (np. fonty z paczki).</summary>
    [BindProperty] public string? ExtraLight { get; set; }

    [BindProperty] public string? ExtraDark { get; set; }

    public int? ThemeId { get; private set; }
    public bool IsPackage { get; private set; }

    [TempData] public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id == null)
        {
            Input = new ThemeInput { Name = "Mój motyw", Key = "moj-motyw", Version = "1.0.0" };
            return Page();
        }

        var theme = await context.Themes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (theme == null)
        {
            return NotFound();
        }

        if (theme.Source == ThemeSource.BuiltIn)
        {
            return Redirect("/admin/themes");
        }

        ThemeId = theme.Id;
        IsPackage = theme.Source == ThemeSource.Package;
        Input = new ThemeInput
        {
            Name = theme.Name,
            Key = theme.Key,
            Version = theme.Version,
            Author = theme.Author,
            Description = theme.Description
        };
        (Light, ExtraLight) = Split(ThemeVariables.Parse(theme.LightVariablesJson));
        (Dark, ExtraDark) = Split(ThemeVariables.Parse(theme.DarkVariablesJson));
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        Theme? theme = null;
        if (id != null)
        {
            theme = await context.Themes.FirstOrDefaultAsync(t => t.Id == id);
            if (theme == null || theme.Source == ThemeSource.BuiltIn)
            {
                return NotFound();
            }

            ThemeId = theme.Id;
            IsPackage = theme.Source == ThemeSource.Package;
            Input.Key = theme.Key; // klucz = katalog z plikami paczki, więc po utworzeniu się nie zmienia
        }

        var light = Merge(Light, ExtraLight, "jasny");
        var dark = Merge(Dark, ExtraDark, "ciemny");

        if (!ThemePackageService.KeyRegex().IsMatch(Input.Key ?? string.Empty))
        {
            ModelState.AddModelError("Input.Key", "Klucz: 2–60 znaków, małe litery, cyfry i myślnik.");
        }
        else if (theme == null && await context.Themes.AnyAsync(t => t.Key == Input.Key))
        {
            ModelState.AddModelError("Input.Key", "Motyw o takim kluczu już istnieje.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (theme == null)
        {
            theme = new Theme { Key = Input.Key!, Source = ThemeSource.Creator };
            context.Themes.Add(theme);
        }
        else
        {
            theme.UpdatedAt = DateTime.UtcNow;
        }

        theme.Name = Input.Name.Trim();
        theme.Version = Input.Version.Trim();
        theme.Author = string.IsNullOrWhiteSpace(Input.Author) ? null : Input.Author.Trim();
        theme.Description = string.IsNullOrWhiteSpace(Input.Description) ? null : Input.Description.Trim();
        theme.LightVariablesJson = ThemeVariables.Serialize(light);
        theme.DarkVariablesJson = ThemeVariables.Serialize(dark);

        await context.SaveChangesAsync();
        siteSettings.Invalidate();
        StatusMessage = $"Zapisano motyw „{theme.Name}”.";
        return Redirect($"/admin/themes/edit/{theme.Id}");
    }

    private Dictionary<string, string> Merge(Dictionary<string, string?> colors, string? extra, string mode)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var definition in ThemeVariables.Editable)
        {
            if (colors.TryGetValue(definition.Name, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                result[definition.Name] = value.Trim();
            }
        }

        var lineNumber = 0;
        foreach (var rawLine in (extra ?? string.Empty).Split('\n'))
        {
            lineNumber++;
            var line = rawLine.Trim().TrimEnd(';');
            if (line.Length == 0)
            {
                continue;
            }

            var separator = line.IndexOf(':');
            if (separator <= 0)
            {
                ModelState.AddModelError(string.Empty, $"Tryb {mode}, linia {lineNumber}: oczekiwano \"--nazwa: wartość\".");
                continue;
            }

            result[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }

        if (ThemeVariables.Validate(result, mode) is { } error)
        {
            ModelState.AddModelError(string.Empty, error);
        }

        return result;
    }

    private static (Dictionary<string, string?> Colors, string Extra) Split(Dictionary<string, string> variables)
    {
        var editable = ThemeVariables.Editable.Select(v => v.Name).ToHashSet();
        var colors = variables.Where(v => editable.Contains(v.Key))
            .ToDictionary(v => v.Key, v => (string?)v.Value);
        var extra = string.Join('\n', variables.Where(v => !editable.Contains(v.Key)).Select(v => $"{v.Key}: {v.Value}"));
        return (colors, extra);
    }

    public class ThemeInput
    {
        [Required(ErrorMessage = "Podaj nazwę motywu.")]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        public string? Key { get; set; }

        [Required]
        [RegularExpression(@"^[0-9A-Za-z.+-]{1,20}$", ErrorMessage = "Wersja w formacie np. 1.0.0.")]
        public string Version { get; set; } = "1.0.0";

        [StringLength(100)]
        public string? Author { get; set; }

        [StringLength(500)]
        public string? Description { get; set; }
    }
}
