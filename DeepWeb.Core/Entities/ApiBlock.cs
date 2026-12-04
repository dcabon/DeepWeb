namespace DeepWeb.Core.Entities;

/// <summary>
/// Blok treści zasilany zewnętrznym API (np. kursy walut, pogoda, pozycja satelity).
/// Sposób pobrania i wyrenderowania danych określa handler wskazany przez <see cref="HandlerKey"/>.
/// </summary>
public class ApiBlock
{
    public int Id { get; set; }

    /// <summary>Nazwa robocza widoczna tylko w panelu.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Nagłówek bloku na stronie (opcjonalny).</summary>
    public string? Title { get; set; }

    /// <summary>Klucz handlera zarejestrowanego w DI, np. "json-template".</summary>
    public string HandlerKey { get; set; } = "json-template";

    public string? EndpointUrl { get; set; }
    public string? AuthHeaderName { get; set; }

    [Sensitive]
    public string? AuthHeaderValue { get; set; }

    /// <summary>Szablon HTML z placeholderami {{ścieżka}}; znaczenie zależy od handlera.</summary>
    public string? Template { get; set; }

    public ApiBlockPlacement Placement { get; set; } = ApiBlockPlacement.HomeSidebar;
    public int SortOrder { get; set; }

    /// <summary>Jak długo serwer trzyma odpowiedź API w pamięci.</summary>
    public int CacheSeconds { get; set; } = 300;

    /// <summary>Co ile sekund przeglądarka odświeża blok; 0 = bez odświeżania.</summary>
    public int RefreshSeconds { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public enum ApiBlockPlacement
{
    HomeSidebar = 0,
    HomeTop = 1,
    ArticleBottom = 2
}
