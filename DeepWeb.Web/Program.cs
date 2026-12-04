using DeepWeb.Infrastructure.Data;
using DeepWeb.Web.Modules.ApiBlocks;
using DeepWeb.Web.Modules.Themes;
using DeepWeb.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.Extensions.WebEncoders;
using System.Threading.RateLimiting;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/Admin", "AdminOnly");
    options.Conventions.AuthorizeFolder("/Setup", "AdminOnly");
    options.Conventions.AllowAnonymousToPage("/Admin/Login");
});

builder.Services.AddHttpContextAccessor();

// Polskie (i inne) znaki w HTML bez zamiany na &#x...; — znaki specjalne HTML nadal są kodowane.
builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
builder.Services.AddScoped<IAuditActorProvider, HttpAuditActorProvider>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ISiteSettingsProvider, SiteSettingsProvider>();
builder.Services.AddSingleton<SiteStoragePaths>();
builder.Services.AddSingleton<SiteAssetStorage>();
builder.Services.AddScoped<ThemePackageService>();

// Moduł bloków API. Własne typy bloków: builder.Services.AddApiBlockHandler<MojHandler>();
builder.Services.AddApiBlocks(builder.Configuration);

// Dane strony muszą przetrwać restart i aktualizację kodu (np. na serwerze Linux pod /var/lib/deepweb).
// Względne ścieżki liczymy od katalogu aplikacji, a nie od bieżącego katalogu procesu (systemd, IIS, Docker).
var connectionString = PersistentStorage.PrepareSqliteConnectionString(
    builder.Configuration.GetConnectionString("DefaultConnection"), builder.Environment.ContentRootPath);
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

// Klucze szyfrujące ciasteczka logowania i tokeny formularzy. Bez zapisu na dysk każdy restart
// wylogowuje admina i unieważnia otwarte formularze.
builder.Services.AddDataProtection()
    .SetApplicationName("DeepWeb")
    .PersistKeysToFileSystem(new DirectoryInfo(PersistentStorage.PrepareDirectory(
        builder.Configuration["DataProtection:KeysPath"] ?? Path.Combine("App_Data", "keys"),
        builder.Environment.ContentRootPath)));

if (!builder.Environment.IsDevelopment())
{
    PersistentStorage.EnsureAdminCredentialsConfigured(builder.Configuration);
}

// Ochrona przed zgadywaniem hasła: limit prób logowania na adres IP.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var isLoginAttempt = HttpMethods.IsPost(context.Request.Method) &&
                             context.Request.Path.StartsWithSegments("/admin/login");
        if (!isLoginAttempt)
        {
            return RateLimitPartition.GetNoLimiter("none");
        }

        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0
        });
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddHsts(options =>
{
    options.Preload = true;
    options.IncludeSubDomains = true;
    options.MaxAge = TimeSpan.FromDays(365);
});

builder.Services.AddHttpsRedirection(options =>
{
    options.RedirectStatusCode = StatusCodes.Status308PermanentRedirect;
    // Za Nginx/Apache aplikacja nie widzi portu HTTPS, więc bez tego żądanie po HTTP nie byłoby
    // przekierowane i trafiałoby na ciasteczka tylko-HTTPS (błąd 500). Inny port: zmienna HTTPS_PORT.
    if (!builder.Environment.IsDevelopment() && string.IsNullOrEmpty(builder.Configuration["HTTPS_PORT"]) &&
        string.IsNullOrEmpty(builder.Configuration["https_port"]))
    {
        options.HttpsPort = 443;
    }
});

// Prod: ciasteczka tylko po HTTPS z prefiksem __Host-. Development: dopuszczamy też http://localhost
// (profil "http"), a prefiks __Host- wymaga flagi Secure, więc lokalnie używamy nazw bez prefiksu.
var isDevelopment = builder.Environment.IsDevelopment();
var cookieSecurePolicy = isDevelopment ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
var cookiePrefix = isDevelopment ? string.Empty : "__Host-";

builder.Services.AddAuthentication("AdminCookie")
    .AddCookie("AdminCookie", options =>
    {
        options.Cookie.Name = cookiePrefix + "DeepWeb.Admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = cookieSecurePolicy;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.LoginPath = "/admin/login";
        options.LogoutPath = "/admin/logout";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy =>
    {
        policy.AddAuthenticationSchemes("AdminCookie");
        policy.RequireAuthenticatedUser();
    });
});

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = cookiePrefix + "DeepWeb.AntiForgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    context.Database.Migrate();
    DataSeeder.Seed(context);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseForwardedHeaders();
app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] =
        "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()";
    context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
    context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-site";
    context.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'; object-src 'none'; " +
        "img-src 'self' data: https: https://www.google-analytics.com https://www.googletagmanager.com; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' data: https://fonts.gstatic.com; " +
        "script-src 'self' 'unsafe-inline' https://www.googletagmanager.com https://www.google-analytics.com; " +
        "connect-src 'self' https://www.google-analytics.com https://analytics.google.com https://region1.google-analytics.com; " +
        "upgrade-insecure-requests; block-all-mixed-content";

    await next();
});
app.UseStaticFiles();

var storage = app.Services.GetRequiredService<SiteStoragePaths>();
if (storage.IsSeparateFromWebRoot)
{
    // Dane strony poza wwwroot: serwujemy tylko katalogi, które sami zapisujemy.
    foreach (var folder in new[] { "uploads", "themes" })
    {
        var path = Path.Combine(storage.Root, folder);
        Directory.CreateDirectory(path);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(path),
            RequestPath = "/" + folder
        });
    }
}
app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<SetupGateMiddleware>();

app.MapGet("/robots.txt", (HttpContext context) =>
{
    var baseUrl = $"{context.Request.Scheme}://{context.Request.Host}".TrimEnd('/');
    var body = $"""
User-agent: *
Allow: /
Disallow: /admin/
Disallow: /setup
Sitemap: {baseUrl}/sitemap.xml
""";

    return Results.Text(body, "text/plain; charset=utf-8", Encoding.UTF8);
});

app.MapGet("/sitemap.xml", async (HttpContext context, AppDbContext dbContext) =>
{
    var baseUrl = $"{context.Request.Scheme}://{context.Request.Host}".TrimEnd('/');
    var ns = XNamespace.Get("http://www.sitemaps.org/schemas/sitemap/0.9");
    var urlset = new XElement(ns + "urlset");

    static string ToDate(DateTime value) => value.ToUniversalTime().ToString("yyyy-MM-dd");

    void AddUrl(string path, DateTime? lastModifiedUtc, string priority, string changeFrequency)
    {
        var url = new XElement(ns + "url",
            new XElement(ns + "loc", $"{baseUrl}{path}"),
            new XElement(ns + "priority", priority),
            new XElement(ns + "changefreq", changeFrequency));

        if (lastModifiedUtc.HasValue)
        {
            url.Add(new XElement(ns + "lastmod", ToDate(lastModifiedUtc.Value)));
        }

        urlset.Add(url);
    }

    AddUrl("/", DateTime.UtcNow, "1.0", "daily");
    AddUrl("/quizy", DateTime.UtcNow, "0.8", "daily");
    AddUrl("/szukaj", DateTime.UtcNow, "0.5", "weekly");

    var articles = await dbContext.Articles
        .AsNoTracking()
        .Where(a => a.IsPublished && a.IsActive)
        .Select(a => new { a.Slug, LastModified = a.UpdatedAt ?? a.PublishedAt })
        .ToListAsync();
    foreach (var article in articles)
    {
        AddUrl($"/artykul/{article.Slug}", article.LastModified, "0.9", "weekly");
    }

    var categories = await dbContext.Categories
        .AsNoTracking()
        .Select(c => c.Slug)
        .ToListAsync();
    foreach (var categorySlug in categories)
    {
        AddUrl($"/kategoria/{categorySlug}", DateTime.UtcNow, "0.7", "weekly");
    }

    var tags = await dbContext.Tags
        .AsNoTracking()
        .Select(t => t.Slug)
        .ToListAsync();
    foreach (var tagSlug in tags)
    {
        AddUrl($"/tag/{tagSlug}", DateTime.UtcNow, "0.6", "weekly");
    }

    var quizzes = await dbContext.Quizzes
        .AsNoTracking()
        .Where(q => q.IsPublished && q.IsActive)
        .Select(q => new { q.Slug, q.CreatedAt })
        .ToListAsync();
    foreach (var quiz in quizzes)
    {
        AddUrl($"/quiz/{quiz.Slug}", quiz.CreatedAt, "0.8", "weekly");
    }

    var document = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), urlset);
    return Results.Text(document.ToString(), "application/xml; charset=utf-8", Encoding.UTF8);
});

app.MapGet("/rss.xml", async (HttpContext context, AppDbContext dbContext, ISiteSettingsProvider siteSettings) =>
{
    var baseUrl = $"{context.Request.Scheme}://{context.Request.Host}".TrimEnd('/');
    var atom = XNamespace.Get("http://www.w3.org/2005/Atom");

    var settings = await siteSettings.GetAsync(context.RequestAborted);

    var articles = await dbContext.Articles
        .AsNoTracking()
        .Where(a => a.IsPublished && a.IsActive)
        .OrderByDescending(a => a.PublishedAt)
        .Take(30)
        .Select(a => new { a.Title, a.Slug, a.Summary, a.PublishedAt, Category = a.Category.Name })
        .ToListAsync();

    static string ToRfc822(DateTime value) =>
        DateTime.SpecifyKind(value, DateTimeKind.Utc).ToString("r", System.Globalization.CultureInfo.InvariantCulture);

    var channel = new XElement("channel",
        new XElement("title", settings.SiteTitle),
        new XElement("link", $"{baseUrl}/"),
        new XElement("description", settings.SeoDescription),
        new XElement("language", "pl-PL"),
        new XElement(atom + "link",
            new XAttribute("href", $"{baseUrl}/rss.xml"),
            new XAttribute("rel", "self"),
            new XAttribute("type", "application/rss+xml")));

    if (articles.Count > 0)
    {
        channel.Add(new XElement("lastBuildDate", ToRfc822(articles[0].PublishedAt)));
    }

    foreach (var article in articles)
    {
        var url = $"{baseUrl}/artykul/{article.Slug}";
        channel.Add(new XElement("item",
            new XElement("title", article.Title),
            new XElement("link", url),
            new XElement("guid", new XAttribute("isPermaLink", "true"), url),
            new XElement("pubDate", ToRfc822(article.PublishedAt)),
            new XElement("category", article.Category),
            new XElement("description", article.Summary)));
    }

    var document = new XDocument(new XDeclaration("1.0", "utf-8", "yes"),
        new XElement("rss",
            new XAttribute("version", "2.0"),
            new XAttribute(XNamespace.Xmlns + "atom", atom),
            channel));
    return Results.Text(document.Declaration + Environment.NewLine + document, "application/rss+xml; charset=utf-8", Encoding.UTF8);
});

app.MapApiBlocks();
app.MapRazorPages();

app.Run();

public partial class Program;
