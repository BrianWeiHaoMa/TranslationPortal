using System.Net;
using System.Text.Json;

namespace TranslationPortal.Engines;

/// <summary>How Gemini's answer to the key check names the key invalid.</summary>
internal static class GeminiKeyCheck
{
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
                IsString(detail, "domain", "googleapis.com") &&
                (IsString(detail, "reason", "API_KEY_INVALID") || IsString(detail, "reason", "API_KEY_EXPIRED")))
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
