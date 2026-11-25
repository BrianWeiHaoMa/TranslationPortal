namespace TranslationPortal.Engines;

/// <summary>The HTTPS destination shared by Gemini's key check and engine requests.</summary>
internal static class GeminiTransport
{
    private static readonly Uri Api = new("https://generativelanguage.googleapis.com/v1beta/");
    private static readonly (HttpClient Client, SocketsHttpHandler Handler) Transport = CreateTransport();

    internal static (bool Redirects, bool Proxy, bool Cookies, bool ActivityPropagation) ConnectionOptions => (
        Transport.Handler.AllowAutoRedirect, Transport.Handler.UseProxy, Transport.Handler.UseCookies,
        Transport.Handler.ActivityHeadersPropagator is not null);

    private static (HttpClient, SocketsHttpHandler) CreateTransport()
    {
        var handler = new SocketsHttpHandler
        {
            // A redirect could forward the key and, for an engine request, the utterance.
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            ActivityHeadersPropagator = null,
        };
        return (new HttpClient(handler), handler);
    }

    internal static HttpRequestMessage CreateRequest(HttpMethod method, string resource, string key)
    {
        if (!Uri.TryCreate(Api, resource, out var uri) || !IsProvider(uri))
        {
            throw new ArgumentException("The destination must be the Gemini API.", nameof(resource));
        }

        var request = new GeminiRequest(method, uri);
        request.Headers.Add("x-goog-api-key", key);
        return request;
    }

    internal static Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send)
    {
        if (request.RequestUri is not { } uri || !IsProvider(uri) || request.Headers.Host is not null)
        {
            throw new ArgumentException("The destination must be the Gemini API.", nameof(request));
        }

        return send is null ? Transport.Client.SendAsync(request, cancel) : send(request, cancel);
    }

    private static bool IsProvider(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Api.Scheme &&
        uri.Host == Api.Host && uri.Port == Api.Port && uri.UserInfo.Length == 0;

    private sealed class GeminiRequest(HttpMethod method, Uri uri) : HttpRequestMessage(method, uri)
    {
        // The runtime can trace this string when HTTP diagnostics are enabled.
        public override string ToString() => "Gemini HTTPS request";
    }
}
