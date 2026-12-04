using System.IO.Compression;
using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Tests;

public class ThemeTests : IClassFixture<DeepWebFactory>
{
    private readonly DeepWebFactory _factory;

    public ThemeTests(DeepWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Package_installs_activates_styles_the_site_and_exports_back()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var zip = Zip(
            ("moj-motyw/theme.json", """
                {
                  "key": "sunset", "name": "Zachód", "version": "1.2.0", "author": "Studio X",
                  "variables": { "light": { "--accent": "#ff6600", "--font-body": "'Georgia', serif" },
                                 "dark": { "--accent": "#ff8833" } }
                }
                """),
            ("moj-motyw/theme.css", ".navbar { border-bottom: 3px solid var(--accent); }"),
            ("moj-motyw/assets/bg.png", "PNG"),
            ("__MACOSX/moj-motyw/._theme.json", "junk"));

        var install = await InstallAsync(admin, zip);
        Assert.Equal(HttpStatusCode.Redirect, install.StatusCode);
        Assert.Contains("Zainstalowano motyw „Zachód” 1.2.0", await admin.GetStringAsync("/admin/themes"));

        var theme = await _factory.WithDbAsync(db => db.Themes.SingleAsync(t => t.Key == "sunset"));
        Assert.True(theme.HasStylesheet);

        var token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/admin/themes");
        await admin.PostAsync("/admin/themes?handler=Activate", SecurityTests.Form(token, ("key", "sunset")));

        var html = await _factory.CreateHttpsClient().GetStringAsync("/");
        Assert.Contains(":root:not([data-theme=\"dark\"]){--accent:#ff6600;--font-body:'Georgia', serif;}", html);
        Assert.Contains(":root[data-theme=\"dark\"]{--accent:#ff8833;}", html);
        Assert.Contains("/themes/sunset/theme.css?v=", html);
        Assert.Contains("border-bottom: 3px", await _factory.CreateHttpsClient().GetStringAsync("/themes/sunset/theme.css"));

        var export = await admin.GetAsync($"/admin/themes?handler=Export&id={theme.Id}");
        Assert.Equal("application/zip", export.Content.Headers.ContentType!.MediaType);
        using var exported = new ZipArchive(await export.Content.ReadAsStreamAsync());
        Assert.Equal(new[] { "assets/bg.png", "theme.css", "theme.json" },
            exported.Entries.Select(e => e.FullName).Order().ToArray());

        // Reset, żeby inne testy widziały style bazowe.
        await admin.PostAsync("/admin/themes?handler=Activate", SecurityTests.Form(token));
    }

    [Theory]
    [InlineData("../evil/theme.css", "Niedozwolona ścieżka")]
    [InlineData("assets/x.svg", "Niedozwolony plik")]
    [InlineData("script.js", "Niedozwolony plik")]
    public async Task Unsafe_package_contents_are_rejected(string path, string expectedError)
    {
        var admin = await _factory.CreateAdminClientAsync();
        var zip = Zip(("theme.json", """{"key":"zly","name":"Zły"}"""), (path, "x"));

        await InstallAsync(admin, zip);

        Assert.Contains(expectedError, await admin.GetStringAsync("/admin/themes"));
        Assert.False(await _factory.WithDbAsync(db => db.Themes.AnyAsync(t => t.Key == "zly")));
    }

    [Theory]
    [InlineData("""{"key":"Bad Key","name":"X"}""", "key")]
    [InlineData("""{"key":"classic","name":"X"}""", "wbudowanego")]
    [InlineData("""{"key":"css-break","name":"X","variables":{"light":{"--accent":"red;}</style><script>"}}}""", "niedozwolona wartość")]
    public async Task Invalid_manifests_are_rejected(string manifest, string expectedError)
    {
        var admin = await _factory.CreateAdminClientAsync();

        await InstallAsync(admin, Zip(("theme.json", manifest)));

        Assert.Contains(expectedError, await admin.GetStringAsync("/admin/themes"));
    }

    [Fact]
    public async Task Creator_saves_a_theme_and_rejects_values_that_break_out_of_css()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/admin/themes/edit");

        var bad = await admin.PostAsync("/admin/themes/edit", SecurityTests.Form(token,
            ("Input.Name", "Zły"), ("Input.Key", "zly-kreator"), ("Input.Version", "1.0.0"),
            ("Light[--accent]", "red}body{display:none")));
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
        Assert.Contains("niedozwolona wartość", await bad.Content.ReadAsStringAsync());

        var good = await admin.PostAsync("/admin/themes/edit", SecurityTests.Form(token,
            ("Input.Name", "Mięta"), ("Input.Key", "mieta"), ("Input.Version", "1.0.0"),
            ("Light[--accent]", "#10b981"), ("Light[--bg-primary]", ""), ("Dark[--accent]", "#34d399"),
            ("ExtraLight", "--font-display: 'Inter', sans-serif;")));
        Assert.Equal(HttpStatusCode.Redirect, good.StatusCode);

        var theme = await _factory.WithDbAsync(db => db.Themes.SingleAsync(t => t.Key == "mieta"));
        Assert.Equal("""{"--accent":"#10b981","--font-display":"'Inter', sans-serif"}""", theme.LightVariablesJson);
        Assert.Equal("""{"--accent":"#34d399"}""", theme.DarkVariablesJson);
    }

    private static async Task<HttpResponseMessage> InstallAsync(HttpClient admin, byte[] zip)
    {
        var token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/admin/themes");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new ByteArrayContent(zip), "package", "theme.zip" }
        };
        return await admin.PostAsync("/admin/themes?handler=Install", form);
    }

    private static byte[] Zip(params (string Path, string Content)[] files)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var writer = new StreamWriter(archive.CreateEntry(path).Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }

        return buffer.ToArray();
    }
}
