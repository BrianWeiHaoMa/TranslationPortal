using System.Net;
using System.Text.Json;

namespace TranslationPortal.Engines;

internal static class GeminiKeyCheck
{
    internal static async Task<GeminiKeyCheckResult> CheckAsync(
        string key, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var request = GeminiTransport.CreateRequest(HttpMethod.Get, "models", key);
        // With no content object, .NET's HTTP/1.1 handler may replay a GET after an empty reply.
        request.Version = HttpVersion.Version11;
        request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
        request.Content = new ByteArrayContent([]);
        try
        {
            using var response = await GeminiTransport.SendAsync(request, deadline.Token, send).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return GeminiKeyCheckResult.Accepted;
            }

            using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: deadline.Token).ConfigureAwait(false);
            try
            {
                return IsRejected(json.RootElement, response.StatusCode) ? GeminiKeyCheckResult.Rejected : GeminiKeyCheckResult.Unchecked;
            }
            catch (InvalidOperationException)
            {
                // An incomplete surrogate can fail during string decoding after JSON parsing succeeds.
                return GeminiKeyCheckResult.Unchecked;
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or JsonException)
        {
            // Provider response text and transport exceptions are never returned to the caller.
            return GeminiKeyCheckResult.Unchecked;
        }
    }

    internal static bool IsRejected(JsonElement root, HttpStatusCode status)
    {
        if (!TryProperty(root, "error", out var error))
        {
            return false;
        }

        // Interactions uses a string error code. Models can return a legacy Google RPC error.
        if ((status == HttpStatusCode.Unauthorized && IsString(error, "code", "authentication")) ||
            IsString(error, "message", "API key not valid. Please pass a valid API key.") ||
            IsString(error, "message", "Your API key was reported as leaked. Please use another API key."))
        {
            return true;
        }

        if (!TryProperty(error, "details", out var details) || details.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var detail in details.EnumerateArray())
        {
            if (IsString(detail, "@type", "type.googleapis.com/google.rpc.ErrorInfo") &&
                IsString(detail, "domain", "googleapis.com") && IsString(detail, "reason", "API_KEY_INVALID"))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryProperty(JsonElement value, string name, out JsonElement property)
    {
        property = default;
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out property);
    }

    private static bool IsString(JsonElement value, string name, string expected) =>
        TryProperty(value, name, out var property) && property.ValueKind == JsonValueKind.String && property.ValueEquals(expected);
}
