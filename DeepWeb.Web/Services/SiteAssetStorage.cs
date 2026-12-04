namespace DeepWeb.Web.Services;

/// <summary>
/// Zapis plików tożsamości serwisu (logo, favicon) w {Storage}/uploads.
/// Akceptuje tylko formaty rastrowe: SVG mógłby nieść skrypt wykonywany w domenie serwisu.
/// </summary>
public sealed class SiteAssetStorage(SiteStoragePaths storage)
{
    public const long MaxBytes = 1024 * 1024;

    public static readonly IReadOnlyList<string> LogoExtensions = [".png", ".jpg", ".jpeg", ".webp"];
    public static readonly IReadOnlyList<string> FaviconExtensions = [".ico", ".png", ".jpg", ".jpeg", ".webp"];

    public static string? Validate(IFormFile file, IReadOnlyList<string> allowedExtensions)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!allowedExtensions.Contains(extension))
        {
            return $"Dozwolone typy plików: {string.Join(", ", allowedExtensions)}.";
        }

        if (file.Length > MaxBytes)
        {
            return "Plik jest za duży. Maksymalny rozmiar to 1 MB.";
        }

        return HasExpectedSignature(file, extension) ? null : "Zawartość pliku nie pasuje do jego rozszerzenia.";
    }

    /// <summary>Zapisuje plik i usuwa poprzedni (tylko jeśli leżał w tym samym katalogu uploads).</summary>
    public async Task<string> SaveAsync(IFormFile file, string folder, string? previousPath)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{folder.TrimEnd('s')}-{Guid.NewGuid():N}{extension}";
        var directory = Path.Combine(storage.Root, "uploads", folder);
        Directory.CreateDirectory(directory);

        await using (var stream = File.Create(Path.Combine(directory, fileName)))
        {
            await file.CopyToAsync(stream);
        }

        var publicPrefix = $"/uploads/{folder}/";
        if (previousPath?.StartsWith(publicPrefix, StringComparison.OrdinalIgnoreCase) == true)
        {
            var previousFile = Path.Combine(directory, Path.GetFileName(previousPath));
            if (File.Exists(previousFile))
            {
                File.Delete(previousFile);
            }
        }

        return publicPrefix + fileName;
    }

    private static bool HasExpectedSignature(IFormFile file, string extension)
    {
        Span<byte> header = stackalloc byte[12];
        using var stream = file.OpenReadStream();
        var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        header = header[..read];

        return extension switch
        {
            ".png" => header.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 }),
            ".jpg" or ".jpeg" => header.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
            ".webp" => read >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8),
            ".ico" => header.StartsWith(new byte[] { 0x00, 0x00, 0x01, 0x00 }),
            _ => false
        };
    }
}
