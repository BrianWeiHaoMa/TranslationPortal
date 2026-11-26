namespace TranslationPortal.Engines;

/// <summary>The model download's HTTPS connection: GET requests for the manifest's addresses only (R3).</summary>
internal static class LocalModelTransport
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        // A model address answers with a redirect to its content's storage; the request carries nothing to forward.
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        UseProxy = false,
        UseCookies = false,
        ActivityHeadersPropagator = null,
        ConnectTimeout = TimeSpan.FromSeconds(30),
    });

    internal static Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, LocalModelManifest manifest,
        CancellationToken cancel, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send)
    {
        if (request.Method != HttpMethod.Get || request.Content is not null || request.Headers.Any() ||
            !manifest.Files.Any(file => file.Address == request.RequestUri))
        {
            throw new ArgumentException("The download requests only the manifest's addresses.", nameof(request));
        }

        // Headers only: the body is read as a stream, never buffered whole.
        return send is null
            ? Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel)
            : send(request, cancel);
    }
}
