using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DeepWeb.Core.Entities;

namespace DeepWeb.Web.Modules.ApiBlocks;

public interface IApiBlockFetcher
{
    Task<string> GetStringAsync(ApiBlock block, CancellationToken cancellationToken);
    Task<JsonNode?> GetJsonAsync(ApiBlock block, CancellationToken cancellationToken);
}

public sealed class ApiBlockFetchException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Pobiera dane z adresu bloku. Adres wpisuje administrator, ale serwer wykonuje żądanie ze swojej sieci,
/// więc domyślnie odcinamy adresy prywatne/loopback (ochrona przed SSRF), także po przekierowaniach.
/// </summary>
public sealed class ApiBlockFetcher(IHttpClientFactory httpClientFactory) : IApiBlockFetcher
{
    public const string ClientName = "DeepWeb.ApiBlocks";
    public const int MaxResponseBytes = 1024 * 1024;

    public async Task<JsonNode?> GetJsonAsync(ApiBlock block, CancellationToken cancellationToken)
    {
        var body = await GetStringAsync(block, cancellationToken);
        try
        {
            return JsonNode.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new ApiBlockFetchException($"Odpowiedź API nie jest poprawnym JSON-em: {ex.Message}", ex);
        }
    }

    public async Task<string> GetStringAsync(ApiBlock block, CancellationToken cancellationToken)
    {
        var uri = ValidateEndpoint(block.EndpointUrl)
                  ?? throw new ApiBlockFetchException("Brak poprawnego adresu API (wymagany http:// lub https://).");

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (!string.IsNullOrWhiteSpace(block.AuthHeaderName) && !string.IsNullOrEmpty(block.AuthHeaderValue))
        {
            request.Headers.TryAddWithoutValidation(block.AuthHeaderName.Trim(), block.AuthHeaderValue);
        }

        var client = httpClientFactory.CreateClient(ClientName);
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiBlockFetchException("API nie odpowiedziało w wymaganym czasie.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ApiBlockFetchException($"Nie udało się połączyć z API: {ex.Message}", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new ApiBlockFetchException($"API zwróciło status {(int)response.StatusCode} {response.ReasonPhrase}.");
            }

            if (response.Content.Headers.ContentLength > MaxResponseBytes)
            {
                throw new ApiBlockFetchException("Odpowiedź API przekracza limit 1 MB.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > MaxResponseBytes)
                {
                    throw new ApiBlockFetchException("Odpowiedź API przekracza limit 1 MB.");
                }

                buffer.Write(chunk, 0, read);
            }

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
    }

    public static Uri? ValidateEndpoint(string? endpointUrl)
    {
        if (!Uri.TryCreate(endpointUrl?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return null;
        }

        return uri;
    }

    public static SocketsHttpHandler CreatePrimaryHandler(bool allowPrivateNetworks) => new()
    {
        UseProxy = false,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        // Sprawdzamy adres IP w momencie łączenia, więc nie obejdzie tego DNS rebinding ani przekierowanie.
        ConnectCallback = async (context, cancellationToken) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            var allowed = addresses.Where(a => allowPrivateNetworks || !IsPrivateAddress(a)).ToList();
            if (allowed.Count == 0)
            {
                throw new HttpRequestException(
                    $"adres {context.DnsEndPoint.Host} wskazuje na sieć prywatną lub lokalną (zablokowane).");
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(allowed.ToArray(), context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    };

    public static bool IsPrivateAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var first = address.GetAddressBytes()[0];
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast ||
                   (first & 0xFE) == 0xFC; // fc00::/7 unique local
        }

        var b = address.GetAddressBytes();
        return b[0] switch
        {
            0 or 10 or 127 => true,
            100 => b[1] >= 64 && b[1] <= 127,        // 100.64.0.0/10 (CGNAT)
            169 => b[1] == 254,                        // link-local, metadane chmury
            172 => b[1] >= 16 && b[1] <= 31,
            192 => b[1] == 168 || (b[1] == 0 && b[2] == 0),
            198 => b[1] == 18 || b[1] == 19,           // benchmarking
            >= 224 => true,                            // multicast / zarezerwowane
            _ => false
        };
    }
}
