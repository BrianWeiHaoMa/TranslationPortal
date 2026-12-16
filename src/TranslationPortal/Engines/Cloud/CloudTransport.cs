namespace TranslationPortal.Engines;

/// <summary>
/// Every cloud provider's one connection: a request goes only to the destination of the provider whose key it carries,
/// and is refused before it is sent for any other host.
/// </summary>
internal static class CloudTransport
{
    private static readonly (HttpClient Client, SocketsHttpHandler Handler) Transport = CreateTransport();

    internal static (bool Redirects, bool Proxy, bool Cookies, bool ActivityPropagation) ConnectionOptions => (
        Transport.Handler.AllowAutoRedirect, Transport.Handler.UseProxy, Transport.Handler.UseCookies,
        Transport.Handler.ActivityHeadersPropagator is not null);

    internal static TimeSpan PooledConnectionIdleTimeout => Transport.Handler.PooledConnectionIdleTimeout;

    internal static TimeSpan StepTimeout => Transport.Client.Timeout;

    // Return once response headers arrive so HTTP error codes classify even if the server drops an error body (G19).
    internal const HttpCompletionOption ResponseCompletion = HttpCompletionOption.ResponseHeadersRead;

    private static (HttpClient, SocketsHttpHandler) CreateTransport()
    {
        var handler = new SocketsHttpHandler
        {
            // A redirect could forward the key and, for an engine request, the utterance.
            AllowAutoRedirect = false,
            // Follow the Windows system proxy (N4).
            UseProxy = true,
            UseCookies = false,
            ActivityHeadersPropagator = null,
            // Recycle idle pooled connections before silent network drops after a call pause; steps never retry (G19).
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(20),
        };
        // Explicit 100 s request timeout, enforced across headers and response body together by cloud steps (G19).
        return (new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(100) }, handler);
    }

    internal static HttpRequestMessage CreateRequest(CloudProvider provider, HttpMethod method, string resource, string key)
    {
        if (!Uri.TryCreate(provider.Destination, resource, out var uri) || !IsDestination(provider, uri))
        {
            throw new ArgumentException($"The destination must be the {provider.Label} API.", nameof(resource));
        }

        var request = new CloudRequest(method, uri);
        request.Headers.Add(provider.KeyHeader, key);
        return request;
    }

    internal static Task<HttpResponseMessage> SendAsync(CloudProvider provider, HttpRequestMessage request, CancellationToken cancel,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send)
    {
        if (request.RequestUri is not { } uri || !IsDestination(provider, uri) || request.Headers.Host is not null)
        {
            throw new ArgumentException($"The destination must be the {provider.Label} API.", nameof(request));
        }

        return send is null
            ? Transport.Client.SendAsync(request, ResponseCompletion, cancel)
            : send(request, cancel);
    }

    private static bool IsDestination(CloudProvider provider, Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
        uri.Scheme == provider.Destination.Scheme && uri.Host == provider.Destination.Host && uri.Port == provider.Destination.Port &&
        uri.UserInfo.Length == 0;

    private sealed class CloudRequest(HttpMethod method, Uri uri) : HttpRequestMessage(method, uri)
    {
        // The runtime can trace this string when HTTP diagnostics are enabled.
        public override string ToString() => "Cloud provider HTTPS request";
    }
}
