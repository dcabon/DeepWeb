using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace DeepWeb.Tests;

/// <summary>
/// Restart serwera (np. systemctl restart deepweb) nie może gubić treści ani wylogowywać admina.
/// Dwie fabryki z tymi samymi katalogami danych udają ten sam serwer przed i po restarcie.
/// </summary>
public class PersistenceTests
{
    private sealed class ServerFactory(string dataDir) : DeepWebFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            // Względna ścieżka jak w produkcyjnej konfiguracji: liczona od katalogu aplikacji, katalog tworzony sam.
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={Path.Combine(dataDir, "db", "site.db")}");
            builder.UseSetting("Storage:Path", Path.Combine(dataDir, "storage"));
            builder.UseSetting("DataProtection:KeysPath", Path.Combine(dataDir, "keys"));
        }
    }

    [Fact]
    public async Task Content_and_admin_session_survive_a_restart()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), $"deepweb-restart-{Guid.NewGuid():N}");
        try
        {
            string cookie;
            using (var before = new ServerFactory(dataDir))
            {
                var admin = await before.CreateAdminClientAsync();
                var token = await DeepWebFactory.GetAntiforgeryTokenAsync(admin, "/admin/articles");
                var categoryId = await before.WithDbAsync(db => db.Categories.Select(c => c.Id).FirstAsync());
                var created = await admin.PostAsync("/admin/articles?handler=Create", SecurityTests.Form(token,
                    ("title", "Przetrwa restart"), ("summary", ""), ("content", "<p>x</p>"),
                    ("categoryId", categoryId.ToString()), ("isPublished", "true")));
                Assert.Equal(HttpStatusCode.OK, created.StatusCode);

                var login = await DeepWebFactory.LoginAsync(before.CreateHttpsClient(), DeepWebFactory.AdminLogin, DeepWebFactory.AdminPassword);
                cookie = login.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("__Host-DeepWeb.Admin=")).Split(';')[0];
            }

            Assert.True(File.Exists(Path.Combine(dataDir, "db", "site.db")));
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(dataDir, "keys"), "*.xml"));

            using var after = new ServerFactory(dataDir);
            var anonymous = after.CreateHttpsClient();
            Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/artykul/przetrwa-restart")).StatusCode);

            var returning = after.CreateHttpsClient();
            returning.DefaultRequestHeaders.Add("Cookie", cookie);
            Assert.Equal(HttpStatusCode.OK, (await returning.GetAsync("/admin")).StatusCode);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataDir, recursive: true);
        }
    }
}
