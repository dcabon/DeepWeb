using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Tests;

public class SetupWizardTests : IClassFixture<FreshInstallFactory>
{
    private readonly FreshInstallFactory _factory;

    public SetupWizardTests(FreshInstallFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Wizard_gates_the_site_configures_it_step_by_step_and_unlocks_it()
    {
        var anonymous = _factory.CreateHttpsClient();

        // Świeża instalacja: każda strona prowadzi do kreatora, a kreator wymaga logowania.
        var home = await anonymous.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, home.StatusCode);
        Assert.Equal("/setup", home.Headers.Location!.OriginalString);
        var setup = await anonymous.GetAsync("/setup");
        Assert.Equal(HttpStatusCode.Redirect, setup.StatusCode);
        Assert.StartsWith("/admin/login", setup.Headers.Location!.PathAndQuery);

        var admin = await _factory.CreateAdminClientAsync();
        Assert.Equal("/setup", (await admin.GetAsync("/admin")).Headers.Location!.OriginalString);

        // Krok 1: nazwa.
        var token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/setup/1");
        var invalid = await admin.PostAsync("/setup/1?handler=Name", SecurityTests.Form(token, ("Name.SiteTitle", "")));
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        Assert.Contains("Podaj nazwę serwisu.", await invalid.Content.ReadAsStringAsync());

        var step1 = await admin.PostAsync("/setup/1?handler=Name", SecurityTests.Form(token,
            ("Name.SiteTitle", "Kuchnia <Ady>"), ("Name.HomePageH1", ""), ("Name.HomePageSubtitle", "Przepisy na co dzień")));
        Assert.Equal("/setup/2", step1.Headers.Location!.OriginalString);

        // Krok 2: logo + motyw.
        token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/setup/2");
        using var appearance = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent("forest"), "themeKey" },
            { Png("logo.png"), "logoFile", "logo.png" }
        };
        var step2 = await admin.PostAsync("/setup/2?handler=Appearance", appearance);
        Assert.Equal("/setup/3", step2.Headers.Location!.OriginalString);

        // Krok 3: SEO.
        token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/setup/3");
        var step3 = await admin.PostAsync("/setup/3?handler=Seo", SecurityTests.Form(token,
            ("Seo.SeoDescription", "Proste przepisy kuchni domowej, krok po kroku."), ("Seo.SeoKeywords", "przepisy, kuchnia")));
        Assert.Equal("/setup/4", step3.Headers.Location!.OriginalString);

        // Dopóki nie zakończono, strona nadal jest zablokowana.
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/")).StatusCode);

        token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/setup/4");
        var finish = await admin.PostAsync("/setup/4?handler=Finish", SecurityTests.Form(token));
        Assert.Equal("/", finish.Headers.Location!.OriginalString);

        var settings = await _factory.WithDbAsync(db => db.SiteSettings.SingleAsync());
        Assert.True(settings.IsSetupCompleted);
        Assert.Equal("Kuchnia <Ady>", settings.SiteTitle);
        Assert.Equal("Kuchnia <Ady>", settings.HomePageH1);
        Assert.Equal("forest", settings.ActiveThemeKey);
        Assert.StartsWith("/uploads/logos/logo-", settings.LogoPath);

        var html = await anonymous.GetStringAsync("/");
        Assert.Contains("<title>Kuchnia &lt;Ady&gt;</title>", html);
        Assert.Contains("Proste przepisy kuchni domowej", html);
        Assert.Contains($"src=\"{settings.LogoPath}\"", html);
        Assert.Contains("--accent:#2f6b3a", html);
    }

    [Fact]
    public async Task Logo_upload_rejects_svg_and_files_with_a_fake_extension()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/setup/2");

        foreach (var (name, content) in new[]
                 {
                     ("logo.svg", new ByteArrayContent("<svg onload=alert(1)/>"u8.ToArray())),
                     ("logo.png", new ByteArrayContent("<html>not a png</html>"u8.ToArray()))
                 })
        {
            using var form = new MultipartFormDataContent
            {
                { new StringContent(token), "__RequestVerificationToken" },
                { content, "logoFile", name }
            };
            var response = await admin.PostAsync("/setup/2?handler=Appearance", form);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Logo:", await response.Content.ReadAsStringAsync());
        }
    }

    internal static ByteArrayContent Png(string name)
    {
        // Najmniejszy poprawny PNG 1x1.
        var bytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return content;
    }
}
