using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DeepWeb.Core.Entities;

namespace DeepWeb.Web.Modules.Themes;

/// <summary>
/// Zmienne CSS motywu. Kreator edytuje listę <see cref="Editable"/>; paczki mogą ustawić dowolną
/// zmienną "--nazwa" (np. fonty), byle przeszła walidację — wartości trafiają do inline &lt;style&gt;.
/// </summary>
public static partial class ThemeVariables
{
    public sealed record Definition(string Name, string Label, string LightDefault, string DarkDefault);

    /// <summary>Wartości domyślne = style bazowe z site.css.</summary>
    public static readonly IReadOnlyList<Definition> Editable =
    [
        new("--accent", "Kolor akcentu (linki, przyciski)", "#8b2c2a", "#b03a36"),
        new("--accent-hover", "Akcent po najechaniu", "#a33633", "#c84642"),
        new("--bg-primary", "Tło główne", "#ffffff", "#050608"),
        new("--bg-secondary", "Tło dodatkowe (karty, sekcje)", "#f5f6f8", "#0b0d12"),
        new("--text-primary", "Tekst — nagłówki", "#1e1e1e", "#f4f5f7"),
        new("--text-secondary", "Tekst — treść", "#474747", "#d1d5db"),
        new("--text-muted", "Tekst — przygaszony", "#717171", "#9a9a9a"),
        new("--text-light", "Tekst — najjaśniejszy", "#b6b6b6", "#6b7280"),
        new("--border-color", "Obramowania", "#e2e4ea", "#2a2e3a"),
        new("--border-dark", "Obramowania wyraźne", "#2a1414", "#f4f5f7")
    ];

    public const int MaxVariables = 60;

    [GeneratedRegex("^--[a-z0-9][a-z0-9-]{0,40}$")]
    private static partial Regex NameRegex();

    // Bez znaków, którymi dałoby się wyjść z deklaracji albo z tagu <style>.
    [GeneratedRegex(@"^[^;{}<>\\\r\n]{1,200}$")]
    private static partial Regex ValueRegex();

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColorRegex();

    public static bool IsHexColor(string? value) => value != null && HexColorRegex().IsMatch(value);

    public static Dictionary<string, string> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, string>();
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }

    // Wartości nigdy nie trafiają do HTML-a jako JSON (CSS budujemy z rozparsowanego słownika),
    // więc zapisujemy je czytelnie, bez \u0027 itp.
    private static readonly JsonSerializerOptions StorageJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Serialize(IReadOnlyDictionary<string, string> variables) =>
        JsonSerializer.Serialize(variables.OrderBy(v => v.Key, StringComparer.Ordinal)
            .ToDictionary(v => v.Key, v => v.Value), StorageJson);

    /// <summary>Zwraca opis pierwszego błędu albo null, gdy zestaw jest poprawny.</summary>
    public static string? Validate(IReadOnlyDictionary<string, string>? variables, string mode)
    {
        if (variables == null)
        {
            return null;
        }

        if (variables.Count > MaxVariables)
        {
            return $"Tryb {mode}: za dużo zmiennych (max {MaxVariables}).";
        }

        foreach (var (name, value) in variables)
        {
            if (!NameRegex().IsMatch(name))
            {
                return $"Tryb {mode}: niepoprawna nazwa zmiennej \"{name}\" (wymagane --male-litery-i-cyfry).";
            }

            if (!ValueRegex().IsMatch(value.Trim()))
            {
                return $"Tryb {mode}: niedozwolona wartość zmiennej {name}.";
            }
        }

        return null;
    }

    /// <summary>
    /// CSS do wstrzyknięcia po site.css. Selektory mają wyższą specyficzność niż bazowe
    /// (:root / [data-theme="dark"]), a zmienne nieustawione w trybie ciemnym zostają z site.css.
    /// </summary>
    public static string BuildInlineCss(Theme theme)
    {
        var css = new StringBuilder();
        AppendBlock(css, ":root:not([data-theme=\"dark\"])", Parse(theme.LightVariablesJson));
        AppendBlock(css, ":root[data-theme=\"dark\"]", Parse(theme.DarkVariablesJson));
        return css.ToString();
    }

    private static void AppendBlock(StringBuilder css, string selector, Dictionary<string, string> variables)
    {
        var valid = variables.Where(v => NameRegex().IsMatch(v.Key) && ValueRegex().IsMatch(v.Value.Trim())).ToList();
        if (valid.Count == 0)
        {
            return;
        }

        css.Append(selector).Append('{');
        foreach (var (name, value) in valid)
        {
            css.Append(name).Append(':').Append(value.Trim()).Append(';');
        }

        css.Append('}');
    }
}
