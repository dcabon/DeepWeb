using System.Net;
using System.Text.RegularExpressions;
using DeepWeb.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DeepWeb.Tests;

/// <summary>
/// Uruchamia aplikację w trybie Production na tymczasowej bazie SQLite, żeby testy nie dotykały deepweb.db.
/// Limit logowań to 10 prób na 5 minut na fabrykę, więc każda klasa testów dostaje własną instancję.
/// </summary>
public class DeepWebFactory : WebApplicationFactory<Program>
{
    public const string AdminLogin = "test-admin";
    public const string AdminPassword = "Test-Password-123!";

    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"deepweb-tests-{Guid.NewGuid():N}.db");

    /// <summary>Większość testów zakłada serwis po kreatorze; testy kreatora ustawiają false.</summary>
    protected virtual bool SetupCompleted => true;

    // Wgrane logo i paczki motywów nie mogą lądować w wwwroot repozytorium.
    private readonly string _storagePath =
        Path.Combine(Path.GetTempPath(), $"deepweb-tests-storage-{Guid.NewGuid():N}");

    protected virtual string EnvironmentName => "Production";
    protected virtual string ConfiguredLogin => AdminLogin;
    protected virtual string ConfiguredPassword => AdminPassword;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(EnvironmentName);
        builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_databasePath}");
        builder.UseSetting("Storage:Path", _storagePath);
        builder.UseSetting("DataProtection:KeysPath", Path.Combine(_storagePath, "keys"));
        builder.UseSetting("Admin:Username", ConfiguredLogin);
        builder.UseSetting("Admin:Password", ConfiguredPassword);
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        if (SetupCompleted)
        {
            using var scope = host.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settings = context.SiteSettings.OrderBy(s => s.Id).First();
            settings.IsSetupCompleted = true;
            settings.SiteTitle = "Test Site";
            context.SaveChanges();
        }

        return host;
    }

    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        // Ciasteczka mają flagę Secure i prefiks __Host-, więc klient musi rozmawiać po HTTPS.
        BaseAddress = new Uri("https://deepweb.test"),
        AllowAutoRedirect = false
    });

    public async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = CreateHttpsClient();
        var response = await LoginAsync(client, AdminLogin, AdminPassword);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return client;
    }

    public static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string? login, string? password)
    {
        var token = await GetAntiforgeryTokenAsync(client, "/admin/login");
        return await client.PostAsync("/admin/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = login ?? string.Empty,
            ["password"] = password ?? string.Empty,
            ["__RequestVerificationToken"] = token
        }));
    }

    public static async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url);
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, $"Brak tokenu antiforgery na {url}");
        return match.Groups[1].Value;
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _databasePath, _databasePath + "-wal", _databasePath + "-shm" })
        {
            File.Delete(file);
        }

        if (Directory.Exists(_storagePath))
        {
            Directory.Delete(_storagePath, recursive: true);
        }
    }
}

public class FreshInstallFactory : DeepWebFactory
{
    protected override bool SetupCompleted => false;
}

/// <summary>Brak danych admina. Produkcja w ogóle nie wystartuje, więc logowanie sprawdzamy w Development.</summary>
public class UnconfiguredAdminFactory(string environmentName = "Development") : DeepWebFactory
{
    protected override string EnvironmentName => environmentName;
    protected override string ConfiguredLogin => string.Empty;
    protected override string ConfiguredPassword => string.Empty;
}

public class SamplePasswordFactory : DeepWebFactory
{
    protected override string ConfiguredPassword => "TwojeHaslo123!";
}
