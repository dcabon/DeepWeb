using DeepWeb.Core.Entities;
using DeepWeb.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace DeepWeb.Web.Modules.ApiBlocks;

public sealed record RenderedApiBlock(ApiBlock Block, ApiBlockRenderResult Result);

public sealed class ApiBlockService(
    AppDbContext context,
    IEnumerable<IApiBlockHandler> handlers,
    IApiBlockFetcher fetcher,
    IMemoryCache cache,
    ILogger<ApiBlockService> logger)
{
    private static readonly TimeSpan ErrorCacheTime = TimeSpan.FromSeconds(30);

    public IReadOnlyList<IApiBlockHandler> Handlers { get; } = handlers.OrderBy(h => h.DisplayName).ToList();

    public IApiBlockHandler? FindHandler(string? key) =>
        Handlers.FirstOrDefault(h => string.Equals(h.Key, key, StringComparison.OrdinalIgnoreCase));

    public async Task<IReadOnlyList<RenderedApiBlock>> RenderPlacementAsync(ApiBlockPlacement placement,
        CancellationToken cancellationToken = default)
    {
        var blocks = await context.ApiBlocks
            .AsNoTracking()
            .Where(b => b.IsActive && b.Placement == placement)
            .OrderBy(b => b.SortOrder)
            .ThenBy(b => b.Id)
            .ToListAsync(cancellationToken);

        // Bloki są niezależne, więc wolne API nie blokuje pozostałych.
        var results = await Task.WhenAll(blocks.Select(b => RenderCachedAsync(b, cancellationToken)));
        return blocks.Zip(results, (block, result) => new RenderedApiBlock(block, result)).ToList();
    }

    public async Task<RenderedApiBlock?> RenderActiveByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var block = await context.ApiBlocks.AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id && b.IsActive, cancellationToken);
        return block == null ? null : new RenderedApiBlock(block, await RenderCachedAsync(block, cancellationToken));
    }

    /// <summary>Render z pominięciem cache — podgląd w panelu.</summary>
    public async Task<ApiBlockRenderResult> RenderAsync(ApiBlock block, CancellationToken cancellationToken = default)
    {
        var handler = FindHandler(block.HandlerKey);
        if (handler == null)
        {
            return ApiBlockRenderResult.Fail($"Brak zarejestrowanego handlera \"{block.HandlerKey}\".");
        }

        try
        {
            return await handler.RenderAsync(new ApiBlockContext(block, fetcher), cancellationToken);
        }
        catch (ApiBlockFetchException ex)
        {
            return ApiBlockRenderResult.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Handler {Handler} zgłosił wyjątek dla bloku {BlockId}", block.HandlerKey, block.Id);
            return ApiBlockRenderResult.Fail($"Błąd handlera: {ex.Message}");
        }
    }

    private async Task<ApiBlockRenderResult> RenderCachedAsync(ApiBlock block, CancellationToken cancellationToken)
    {
        // Wersja w kluczu sprawia, że edycja bloku od razu omija stary wpis.
        var version = (block.UpdatedAt ?? block.CreatedAt).Ticks;
        var key = $"DeepWeb.ApiBlock:{block.Id}:{version}";
        if (cache.TryGetValue(key, out ApiBlockRenderResult? cached) && cached != null)
        {
            return cached;
        }

        var result = await RenderAsync(block, cancellationToken);
        if (!result.Success)
        {
            logger.LogWarning("Blok API {BlockId} ({Name}) nie wyrenderował się: {Error}", block.Id, block.Name, result.Error);
        }

        var lifetime = result.Success ? TimeSpan.FromSeconds(Math.Max(0, block.CacheSeconds)) : ErrorCacheTime;
        if (lifetime > TimeSpan.Zero)
        {
            cache.Set(key, result with { Data = null }, lifetime);
        }

        return result;
    }
}
