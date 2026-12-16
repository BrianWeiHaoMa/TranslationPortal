using System.Net.Http.Headers;

namespace TranslationPortal.Engines;

/// <summary>
/// The model download's HTTPS connection: GET requests for the manifest's addresses only (R3), carrying no header but,
/// to resume a stopped download, one open-ended byte <c>Range</c> from an offset past the file's start.
/// </summary>
internal static class LocalModelTransport
{
    private static readonly (HttpClient Client, SocketsHttpHandler Handler) Transport = CreateTransport();

    internal static (bool Redirects, int MaxRedirects, bool Proxy, bool Cookies, bool ActivityPropagation) ConnectionOptions => (
        Transport.Handler.AllowAutoRedirect, Transport.Handler.MaxAutomaticRedirections, Transport.Handler.UseProxy,
        Transport.Handler.UseCookies, Transport.Handler.ActivityHeadersPropagator is not null);

    internal static TimeSpan ConnectTimeout => Transport.Handler.ConnectTimeout;

    private static (HttpClient, SocketsHttpHandler) CreateTransport()
    {
        var handler = new SocketsHttpHandler
        {
            // A model address answers with a redirect to its content's storage; the request carries nothing to forward but its range.
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            // Follow the Windows system proxy for model downloads (N4).
            UseProxy = true,
            UseCookies = false,
            ActivityHeadersPropagator = null,
            ConnectTimeout = TimeSpan.FromSeconds(30),
        };
        return (new HttpClient(handler), handler);
    }

    internal static Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, LocalModelManifest manifest,
        CancellationToken cancel, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send)
    {
        if (request.Method != HttpMethod.Get || request.Content is not null || !CarriesOnlyAResumeRange(request.Headers) ||
            !manifest.Files.Any(file => file.Address == request.RequestUri))
        {
            throw new ArgumentException("The download requests only the manifest's addresses.", nameof(request));
        }

        // Headers only: the body is read as a stream, never buffered whole.
        return send is null
            ? Transport.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel)
            : send(request, cancel);
    }

    private static bool CarriesOnlyAResumeRange(HttpRequestHeaders headers) =>
        headers.All(header => header.Key == "Range") &&
        (headers.Range is null ||
            (headers.Range is { Unit: "bytes", Ranges.Count: 1 } && headers.Range.Ranges.Single() is { From: > 0, To: null }));
}
