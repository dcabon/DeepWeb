using Microsoft.Data.Sqlite;

namespace DeepWeb.Web.Services;

/// <summary>
/// Przygotowanie trwałego miejsca na dane: baza SQLite, klucze Data Protection, wymagane hasło admina.
/// Wywoływane raz przy starcie, zanim aplikacja przyjmie pierwsze żądanie.
/// </summary>
public static class PersistentStorage
{
    /// <summary>Hasło przykładowe z dokumentacji — nie może trafić na serwer produkcyjny.</summary>
    public const string SamplePassword = "TwojeHaslo123!";

    public static string PrepareSqliteConnectionString(string? connectionString, string contentRoot)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Brak ConnectionStrings:DefaultConnection. Ustaw np. ConnectionStrings__DefaultConnection=\"Data Source=/var/lib/deepweb/deepweb.db\".");
        }

        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dataSource = builder.DataSource;
        if (string.IsNullOrEmpty(dataSource) || dataSource == ":memory:" ||
            dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return connectionString;
        }

        var fullPath = Path.GetFullPath(dataSource, contentRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        builder.DataSource = fullPath;
        return builder.ToString();
    }

    public static string PrepareDirectory(string path, string contentRoot)
    {
        var fullPath = Path.GetFullPath(path, contentRoot);
        Directory.CreateDirectory(fullPath);
        return fullPath;
    }

    public static void EnsureAdminCredentialsConfigured(IConfiguration configuration)
    {
        var username = configuration["Admin:Username"];
        var password = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Nie ustawiono danych administratora. Podaj zmienne środowiskowe Admin__Username i Admin__Password.");
        }

        if (password == SamplePassword || password.Length < 12)
        {
            throw new InvalidOperationException(
                "Hasło administratora jest przykładowe lub krótsze niż 12 znaków. Ustaw własne w Admin__Password.");
        }
    }
}
