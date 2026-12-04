using System.Text.Json.Nodes;
using DeepWeb.Core.Entities;

namespace DeepWeb.Web.Modules.ApiBlocks;

/// <summary>
/// Punkt rozszerzenia modułu API Blocks. Własny blok = klasa implementująca ten interfejs,
/// zarejestrowana przez <c>builder.Services.AddApiBlockHandler&lt;MojHandler&gt;()</c>.
/// Po rejestracji handler pojawia się na liście typów w panelu /admin/blocks.
/// </summary>
public interface IApiBlockHandler
{
    /// <summary>Stały, unikalny identyfikator zapisywany w bazie (np. "json-template").</summary>
    string Key { get; }

    string DisplayName { get; }

    string Description { get; }

    /// <summary>Czy w panelu wymagać adresu API.</summary>
    bool RequiresEndpoint => true;

    /// <summary>Czy w panelu pokazywać pole szablonu.</summary>
    bool UsesTemplate => true;

    /// <summary>
    /// Zwraca gotowy HTML bloku. Handler odpowiada za kodowanie danych z API
    /// (np. przez <see cref="MiniTemplate"/> albo <see cref="System.Net.WebUtility.HtmlEncode(string)"/>).
    /// </summary>
    Task<ApiBlockRenderResult> RenderAsync(ApiBlockContext context, CancellationToken cancellationToken);
}

public sealed class ApiBlockContext(ApiBlock block, IApiBlockFetcher fetcher)
{
    public ApiBlock Block { get; } = block;

    /// <summary>Bezpieczny klient HTTP: limit rozmiaru, timeout, blokada adresów sieci prywatnej.</summary>
    public IApiBlockFetcher Fetcher { get; } = fetcher;
}

public sealed record ApiBlockRenderResult(string? Html, string? Error, JsonNode? Data = null)
{
    public bool Success => Error == null;

    public static ApiBlockRenderResult Ok(string html, JsonNode? data = null) => new(html, null, data);

    public static ApiBlockRenderResult Fail(string error, JsonNode? data = null) => new(null, error, data);
}
