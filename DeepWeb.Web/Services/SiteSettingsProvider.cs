using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace DeepWeb.Web.Services;

/// <summary>Tożsamość serwisu i aktywny motyw — to, czego layout potrzebuje przy każdym żądaniu.</summary>
public sealed record SiteContext(SiteSettings Settings, Theme? Theme);

/// <summary>
/// Ustawienia czytane przez layout przy każdym żądaniu, więc trzymamy je w pamięci.
/// Każdy zapis ustawień albo motywów musi wołać <see cref="Invalidate"/>.
/// </summary>
public interface ISiteSettingsProvider
{
    Task<SiteContext> GetContextAsync(CancellationToken cancellationToken = default);
    Task<SiteSettings> GetAsync(CancellationToken cancellationToken = default);
    void Invalidate();
}

public sealed class SiteSettingsProvider(IServiceScopeFactory scopeFactory, IMemoryCache cache) : ISiteSettingsProvider
{
    private const string CacheKey = "DeepWeb.SiteContext";

    public async Task<SiteSettings> GetAsync(CancellationToken cancellationToken = default) =>
        (await GetContextAsync(cancellationToken)).Settings;

    public async Task<SiteContext> GetContextAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(CacheKey, out SiteContext? cached) && cached != null)
        {
            return cached;
        }

        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var settings = await context.SiteSettings
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken) ?? new SiteSettings();

        var theme = settings.ActiveThemeKey == null
            ? null
            : await context.Themes.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Key == settings.ActiveThemeKey, cancellationToken);

        var siteContext = new SiteContext(settings, theme);

        // Nieukończona konfiguracja zmienia się co krok kreatora, więc nie trzymamy jej długo.
        var lifetime = settings.IsSetupCompleted ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(2);
        cache.Set(CacheKey, siteContext, lifetime);
        return siteContext;
    }

    public void Invalidate() => cache.Remove(CacheKey);
}
