namespace DeepWeb.Core.Entities;

/// <summary>
/// Konfiguracja jednej instancji serwisu. Każde wdrożenie DeepWeb ma własny rekord,
/// wypełniany przy pierwszym uruchomieniu przez kreator /setup.
/// </summary>
public class SiteSettings
{
    public int Id { get; set; }
    public string SiteTitle { get; set; } = "Moja strona";
    public string SeoDescription { get; set; } = "Artykuły, poradniki i aktualności.";
    public string SeoKeywords { get; set; } = "artykuły, aktualności";
    public string? FaviconPath { get; set; }
    public string? LogoPath { get; set; }
    /// <summary>Klucz aktywnego motywu (<see cref="Theme.Key"/>); null = style bazowe.</summary>
    public string? ActiveThemeKey { get; set; }
    public string HomePageH1 { get; set; } = "Moja strona";
    public string HomePageSubtitle { get; set; } = "Artykuły, poradniki i aktualności.";

    /// <summary>Dopóki false, każde żądanie trafia do kreatora konfiguracji.</summary>
    public bool IsSetupCompleted { get; set; }
    public DateTime? SetupCompletedAt { get; set; }
}
