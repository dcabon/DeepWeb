namespace DeepWeb.Core.Entities;

/// <summary>
/// Motyw wyglądu: zestaw zmiennych CSS dla trybu jasnego i ciemnego plus opcjonalny arkusz theme.css
/// i zasoby (wwwroot/themes/{Key}/). Motyw powstaje w kreatorze w panelu albo z paczki .zip.
/// </summary>
public class Theme
{
    public int Id { get; set; }

    /// <summary>Identyfikator paczki, np. "ocean". Służy też jako nazwa katalogu w wwwroot/themes.</summary>
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string? Author { get; set; }
    public string? Description { get; set; }

    /// <summary>JSON: {"--accent": "#8b2c2a", ...}</summary>
    public string LightVariablesJson { get; set; } = "{}";

    /// <summary>JSON: {"--accent": "#b03a36", ...}</summary>
    public string DarkVariablesJson { get; set; } = "{}";

    public bool HasStylesheet { get; set; }
    public string? PreviewPath { get; set; }
    public ThemeSource Source { get; set; } = ThemeSource.Creator;
    public DateTime InstalledAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public enum ThemeSource
{
    BuiltIn = 0,
    Creator = 1,
    Package = 2
}
