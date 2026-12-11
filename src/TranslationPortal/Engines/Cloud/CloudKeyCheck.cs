using System.Net;
using System.Text.Json;

namespace TranslationPortal.Engines;

/// <summary>Asks a provider whether a key is valid with one request carrying the key and nothing else (G3).</summary>
internal static class CloudKeyCheck
{
    internal static async Task<CloudKeyCheckResult> CheckAsync(
        CloudProvider provider, string key, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var request = CloudTransport.CreateRequest(provider, HttpMethod.Get, provider.KeyCheckResource, key);
        // With no content object, .NET's HTTP/1.1 handler may replay a GET after an empty reply.
        request.Version = HttpVersion.Version11;
        request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
        request.Content = new ByteArrayContent([]);
        try
        {
            using var response = await CloudTransport.SendAsync(provider, request, deadline.Token, send).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return CloudKeyCheckResult.Accepted;
            }

            using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: deadline.Token).ConfigureAwait(false);
            try
            {
                return provider.IsKeyRejection(json.RootElement, response.StatusCode) ? CloudKeyCheckResult.Rejected : CloudKeyCheckResult.Unchecked;
            }
            catch (InvalidOperationException)
            {
                // An incomplete surrogate can fail during string decoding after JSON parsing succeeds.
                return CloudKeyCheckResult.Unchecked;
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or JsonException)
        {
            // Provider response text and transport exceptions are never returned to the caller.
            return CloudKeyCheckResult.Unchecked;
        }
    }
}
