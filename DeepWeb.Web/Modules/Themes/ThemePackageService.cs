using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using DeepWeb.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Web.Modules.Themes;

public sealed class ThemePackageException(string message) : Exception(message);

/// <summary>Zawartość theme.json — kontrakt paczki motywu (format "deepweb-theme" w wersji 1).</summary>
public sealed class ThemeManifest
{
    public string? Format { get; set; } = "deepweb-theme";
    public int FormatVersion { get; set; } = 1;
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string? Author { get; set; }
    public string? Description { get; set; }
    public ThemeManifestVariables Variables { get; set; } = new();
}

public sealed class ThemeManifestVariables
{
    public Dictionary<string, string> Light { get; set; } = new();
    public Dictionary<string, string> Dark { get; set; } = new();
}

/// <summary>
/// Instalacja i eksport paczek motywów (.zip). Struktura paczki:
/// <code>
/// theme.json            wymagany manifest
/// theme.css             opcjonalny dodatkowy arkusz
/// preview.png|jpg|webp  opcjonalny podgląd do listy / sklepu
/// assets/...            obrazy i fonty używane przez theme.css
/// </code>
/// Pliki trafiają do {Storage}/themes/{key}/ i są serwowane statycznie pod /themes/{key}/.
/// </summary>
public sealed partial class ThemePackageService(AppDbContext context, SiteStoragePaths storage)
{
    public const long MaxPackageBytes = 10 * 1024 * 1024;
    private const long MaxUncompressedBytes = 30 * 1024 * 1024;
    private const int MaxEntries = 300;

    private static readonly HashSet<string> PreviewExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    // Bez .svg/.js/.html — wszystko z paczki jest serwowane z domeny serwisu.
    private static readonly HashSet<string> AssetExtensions =
        [".png", ".jpg", ".jpeg", ".webp", ".gif", ".avif", ".woff", ".woff2", ".ttf", ".otf", ".css"];

    private static readonly JsonSerializerOptions ManifestJson = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        AllowTrailingCommas = true
    };

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,59}$")]
    public static partial Regex KeyRegex();

    [GeneratedRegex(@"^[0-9A-Za-z.+-]{1,20}$")]
    private static partial Regex VersionRegex();

    public string ThemesRoot => Path.Combine(storage.Root, "themes");

    public async Task<(Theme Theme, bool Updated)> InstallAsync(Stream package, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await CopyLimitedAsync(package, buffer, MaxPackageBytes, "Paczka przekracza limit 10 MB.", cancellationToken);
        buffer.Position = 0;

        ZipArchive archive;
        try
        {
            archive = new ZipArchive(buffer, ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            throw new ThemePackageException("Plik nie jest poprawnym archiwum .zip.");
        }

        using (archive)
        {
            var files = CollectFiles(archive);

            if (!files.TryGetValue("theme.json", out var manifestEntry))
            {
                throw new ThemePackageException("W paczce brakuje pliku theme.json.");
            }

            var manifest = await ReadManifestAsync(manifestEntry, cancellationToken);
            ValidateManifest(manifest);

            var existing = await context.Themes.FirstOrDefaultAsync(t => t.Key == manifest.Key, cancellationToken);
            if (existing?.Source == ThemeSource.BuiltIn)
            {
                throw new ThemePackageException($"Klucz \"{manifest.Key}\" należy do motywu wbudowanego — zmień key w theme.json.");
            }

            // Rozpakowujemy obok i podmieniamy katalog dopiero po sukcesie.
            Directory.CreateDirectory(ThemesRoot);
            var staging = Path.Combine(ThemesRoot, $".staging-{Guid.NewGuid():N}");
            string? previewPath = null;
            try
            {
                long total = 0;
                foreach (var (relativePath, entry) in files)
                {
                    if (relativePath == "theme.json")
                    {
                        continue;
                    }

                    var destination = Path.GetFullPath(Path.Combine(staging, relativePath));
                    if (!destination.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    {
                        throw new ThemePackageException($"Niedozwolona ścieżka w paczce: {relativePath}");
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    await using var input = entry.Open();
                    await using var output = File.Create(destination);
                    total += await CopyLimitedAsync(input, output, MaxUncompressedBytes - total,
                        "Rozpakowana paczka przekracza 30 MB.", cancellationToken);

                    if (relativePath.StartsWith("preview.", StringComparison.Ordinal))
                    {
                        previewPath = $"/themes/{manifest.Key}/{relativePath}";
                    }
                }

                var target = ThemeDirectory(manifest.Key);
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, recursive: true);
                }

                Directory.CreateDirectory(staging);
                Directory.Move(staging, target);
            }
            finally
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, recursive: true);
                }
            }

            var theme = existing ?? new Theme { Key = manifest.Key, InstalledAt = DateTime.UtcNow };
            theme.Name = manifest.Name.Trim();
            theme.Version = manifest.Version.Trim();
            theme.Author = Trimmed(manifest.Author, 100);
            theme.Description = Trimmed(manifest.Description, 500);
            theme.LightVariablesJson = ThemeVariables.Serialize(manifest.Variables.Light);
            theme.DarkVariablesJson = ThemeVariables.Serialize(manifest.Variables.Dark);
            theme.HasStylesheet = files.ContainsKey("theme.css");
            theme.PreviewPath = previewPath;
            theme.Source = ThemeSource.Package;
            if (existing == null)
            {
                context.Themes.Add(theme);
            }
            else
            {
                theme.UpdatedAt = DateTime.UtcNow;
            }

            await context.SaveChangesAsync(cancellationToken);
            return (theme, existing != null);
        }
    }

    /// <summary>Paczka gotowa do ponownej instalacji lub sprzedaży w sklepie z motywami.</summary>
    public byte[] Export(Theme theme)
    {
        var manifest = new ThemeManifest
        {
            Key = theme.Key,
            Name = theme.Name,
            Version = theme.Version,
            Author = theme.Author,
            Description = theme.Description,
            Variables = new ThemeManifestVariables
            {
                Light = ThemeVariables.Parse(theme.LightVariablesJson),
                Dark = ThemeVariables.Parse(theme.DarkVariablesJson)
            }
        };

        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifestEntry = archive.CreateEntry("theme.json");
            using (var writer = new StreamWriter(manifestEntry.Open()))
            {
                writer.Write(JsonSerializer.Serialize(manifest, ManifestJson));
            }

            var directory = ThemeDirectory(theme.Key);
            if (Directory.Exists(directory))
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
                    archive.CreateEntryFromFile(file, relative);
                }
            }
        }

        return buffer.ToArray();
    }

    public void DeleteFiles(Theme theme)
    {
        var directory = ThemeDirectory(theme.Key);
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private string ThemeDirectory(string key)
    {
        if (!KeyRegex().IsMatch(key))
        {
            throw new ThemePackageException("Niepoprawny klucz motywu.");
        }

        return Path.Combine(ThemesRoot, key);
    }

    /// <summary>Mapuje wpisy na ścieżki względne, odrzucając wszystko spoza dozwolonej struktury.</summary>
    private static Dictionary<string, ZipArchiveEntry> CollectFiles(ZipArchive archive)
    {
        if (archive.Entries.Count > MaxEntries)
        {
            throw new ThemePackageException($"Paczka ma za dużo plików (max {MaxEntries}).");
        }

        var entries = archive.Entries
            .Select(e => (Path: e.FullName.Replace('\\', '/'), Entry: e))
            .Where(e => !e.Path.EndsWith('/'))
            .Where(e => !e.Path.StartsWith("__MACOSX/", StringComparison.Ordinal) &&
                        !e.Path.EndsWith(".DS_Store", StringComparison.Ordinal) &&
                        !e.Path.EndsWith("Thumbs.db", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Spakowany katalog ("moj-motyw/theme.json") traktujemy jak paczkę bez katalogu.
        var prefix = string.Empty;
        if (entries.All(e => e.Path != "theme.json"))
        {
            var nested = entries.Where(e => e.Path.Count(c => c == '/') == 1 && e.Path.EndsWith("/theme.json")).ToList();
            if (nested.Count == 1)
            {
                prefix = nested[0].Path[..^"theme.json".Length];
            }
        }

        var result = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        foreach (var (fullPath, entry) in entries)
        {
            if (!fullPath.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new ThemePackageException($"Nieoczekiwany plik poza katalogiem motywu: {fullPath}");
            }

            var path = fullPath[prefix.Length..];
            var segments = path.Split('/');
            if (path.StartsWith('/') || segments.Any(s => s is "" or "." or "..") || path.Contains(':'))
            {
                throw new ThemePackageException($"Niedozwolona ścieżka w paczce: {fullPath}");
            }

            var extension = Path.GetExtension(path).ToLowerInvariant();
            var allowed = path switch
            {
                "theme.json" or "theme.css" => true,
                _ when segments.Length == 1 && path.StartsWith("preview.", StringComparison.Ordinal) =>
                    PreviewExtensions.Contains(extension),
                _ when segments[0] == "assets" && segments.Length > 1 => AssetExtensions.Contains(extension),
                _ => false
            };

            if (!allowed)
            {
                throw new ThemePackageException(
                    $"Niedozwolony plik w paczce: {path}. Dozwolone: theme.json, theme.css, preview.(png|jpg|webp), " +
                    $"assets/*({string.Join(", ", AssetExtensions)}).");
            }

            result[path] = entry;
        }

        return result;
    }

    private static async Task<ThemeManifest> ReadManifestAsync(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        if (entry.Length > 64 * 1024)
        {
            throw new ThemePackageException("theme.json jest za duży (max 64 KB).");
        }

        try
        {
            await using var stream = entry.Open();
            return await JsonSerializer.DeserializeAsync<ThemeManifest>(stream, ManifestJson, cancellationToken)
                   ?? throw new ThemePackageException("theme.json jest pusty.");
        }
        catch (JsonException ex)
        {
            throw new ThemePackageException($"theme.json nie jest poprawnym JSON-em: {ex.Message}");
        }
    }

    private static void ValidateManifest(ThemeManifest manifest)
    {
        if (manifest.Format != null && manifest.Format != "deepweb-theme")
        {
            throw new ThemePackageException($"Nieobsługiwany format paczki \"{manifest.Format}\".");
        }

        if (manifest.FormatVersion > 1)
        {
            throw new ThemePackageException(
                $"Paczka wymaga nowszej wersji DeepWeb (formatVersion {manifest.FormatVersion}).");
        }

        if (!KeyRegex().IsMatch(manifest.Key ?? string.Empty))
        {
            throw new ThemePackageException("theme.json: pole \"key\" musi mieć 2–60 znaków: a-z, 0-9, myślnik.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 100)
        {
            throw new ThemePackageException("theme.json: pole \"name\" jest wymagane (max 100 znaków).");
        }

        if (!VersionRegex().IsMatch(manifest.Version ?? string.Empty))
        {
            throw new ThemePackageException("theme.json: pole \"version\" ma niepoprawny format (np. 1.0.0).");
        }

        manifest.Variables ??= new ThemeManifestVariables();
        manifest.Variables.Light ??= new Dictionary<string, string>();
        manifest.Variables.Dark ??= new Dictionary<string, string>();

        var error = ThemeVariables.Validate(manifest.Variables.Light, "jasny")
                    ?? ThemeVariables.Validate(manifest.Variables.Dark, "ciemny");
        if (error != null)
        {
            throw new ThemePackageException("theme.json: " + error);
        }
    }

    private static async Task<long> CopyLimitedAsync(Stream input, Stream output, long limit, string error,
        CancellationToken cancellationToken)
    {
        var chunk = new byte[81920];
        long copied = 0;
        int read;
        while ((read = await input.ReadAsync(chunk, cancellationToken)) > 0)
        {
            copied += read;
            if (copied > limit)
            {
                throw new ThemePackageException(error);
            }

            await output.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return copied;
    }

    private static string? Trimmed(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var t && t.Length > max ? t[..max] : value.Trim();
}
