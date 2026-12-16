using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TranslationPortal.Engines;

/// <summary>
/// Maps non-success Gemini HTTP responses to safe failure causes and sentences without retrying or repeating provider
/// text that could echo an utterance or key (G19, R4).
/// </summary>
internal static partial class GeminiHttpFailures
{
    private static readonly StepFailure RejectedKey = new(FailureCause.KeyRejected, "Gemini rejected the stored API key.");

    // All non-key HTTP failure classes stay on FailureCause.EngineError so wire causes remain unchanged (G19).
    internal static readonly StepFailure ServiceError = new(FailureCause.EngineError,
        "Gemini's service did not answer properly.");
    internal static readonly StepFailure PaymentRequired = new(FailureCause.EngineError,
        "Google asked for payment for this Gemini key. Check billing and credit in Google AI Studio.");
    internal static readonly StepFailure AccessDenied = new(FailureCause.EngineError,
        "This Gemini key's Google project does not have access to Gemini. Check the project in Google AI Studio.");
    internal static readonly StepFailure DailyQuotaReached = new(FailureCause.EngineError,
        "Gemini's daily quota was reached. It returns with the next day's allowance, or check billing and limits in Google AI Studio.");
    internal static readonly StepFailure ShortRateLimited = new(FailureCause.EngineError,
        "Gemini's rate limit was reached. Wait a minute, or check limits in Google AI Studio.");
    internal static readonly StepFailure RateLimited = new(FailureCause.EngineError,
        "Gemini's rate limit or daily quota was reached. Wait a minute, wait for the next day's allowance, or check limits in Google AI Studio.");
    internal static readonly StepFailure ModelRetired = new(FailureCause.EngineError,
        "Gemini no longer serves a model this version of TranslationPortal uses. Update TranslationPortal.");

    private static readonly string[] ViolationFields = ["quotaId", "quotaMetric", "description"];

    internal static async Task<StepFailure> ReadAsync(
        HttpResponseMessage response, StepFailure stepError, CancellationToken readCancel, CancellationToken abandon)
    {
        if (response.StatusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway or
            HttpStatusCode.GatewayTimeout or HttpStatusCode.RequestTimeout)
        {
            return ServiceError;
        }

        if (response.StatusCode is HttpStatusCode.PaymentRequired)
        {
            return PaymentRequired;
        }

        if (response.StatusCode is HttpStatusCode.NotFound)
        {
            return ModelRetired;
        }

        if (response.StatusCode is HttpStatusCode.TooManyRequests)
        {
            using var json = await TryParseJsonAsync(response, readCancel, abandon).ConfigureAwait(false);
            return ClassifyRateLimit(response, json?.RootElement);
        }

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            using var json = await TryParseJsonAsync(response, readCancel, abandon).ConfigureAwait(false);
            if (json is not null && IsKeyRejected(json.RootElement, response.StatusCode))
            {
                return RejectedKey;
            }

            if (response.StatusCode is HttpStatusCode.Forbidden ||
                (json is not null && IsFailedPrecondition(json.RootElement)))
            {
                return AccessDenied;
            }
        }

        return stepError;
    }

    private static async Task<JsonDocument?> TryParseJsonAsync(
        HttpResponseMessage response, CancellationToken readCancel, CancellationToken abandon)
    {
        if (response.Content is null)
        {
            return null;
        }

        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(readCancel).ConfigureAwait(false);
            return await JsonDocument.ParseAsync(stream, cancellationToken: readCancel).ConfigureAwait(false);
        }
        catch (Exception error) when (error is JsonException or IOException or HttpRequestException or OperationCanceledException)
        {
            abandon.ThrowIfCancellationRequested();
            return null;
        }
    }

    private static bool IsKeyRejected(JsonElement root, HttpStatusCode status)
    {
        try
        {
            return GeminiKeyCheck.IsRejected(root, status);
        }
        catch (InvalidOperationException)
        {
            // An incomplete surrogate in a JSON string can fail during string decoding after parsing succeeds.
            return false;
        }
    }

    private static bool IsFailedPrecondition(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("error", out var error) ||
            error.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        return (TryGetString(error, "status", out var status) && status.Equals("FAILED_PRECONDITION", StringComparison.OrdinalIgnoreCase)) ||
            (TryGetString(error, "code", out var code) && code.Equals("failed_precondition", StringComparison.OrdinalIgnoreCase));
    }

    private static StepFailure ClassifyRateLimit(HttpResponseMessage response, JsonElement? root)
    {
        var detailsDaily = false;
        var detailsShort = false;
        var messageDaily = false;
        var messageShort = false;
        TimeSpan? retryDelay = null;

        if (root is { ValueKind: JsonValueKind.Object } body && body.TryGetProperty("error", out var error) &&
            error.ValueKind == JsonValueKind.Object)
        {
            ReadRateLimitDetails(error, ref detailsDaily, ref detailsShort, ref retryDelay);
            if (TryGetString(error, "message", out var message))
            {
                messageDaily = DailyRateLimitText().IsMatch(message);
                messageShort = ShortRateLimitText().IsMatch(message);
            }
        }

        if (retryDelay is null)
        {
            retryDelay = RetryAfterDelay(response);
        }

        if (detailsDaily != detailsShort)
        {
            return detailsDaily ? DailyQuotaReached : ShortRateLimited;
        }

        if (detailsDaily)
        {
            return RateLimited;
        }

        if (messageDaily != messageShort)
        {
            return messageDaily ? DailyQuotaReached : ShortRateLimited;
        }

        if (messageDaily)
        {
            return RateLimited;
        }

        if (retryDelay is { } delay && delay > TimeSpan.Zero && delay <= TimeSpan.FromMinutes(5))
        {
            return ShortRateLimited;
        }

        return RateLimited;
    }

    private static TimeSpan? RetryAfterDelay(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter?.Delta is { } headerDelta && headerDelta > TimeSpan.Zero)
        {
            return headerDelta;
        }

        if (response.Headers.RetryAfter?.Date is { } retryDate && response.Headers.Date is { } responseDate &&
            retryDate > responseDate)
        {
            return retryDate - responseDate;
        }

        return null;
    }

    private static void ReadRateLimitDetails(JsonElement error, ref bool daily, ref bool shortTerm, ref TimeSpan? retryDelay)
    {
        if (!error.TryGetProperty("details", out var details) || details.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var detail in details.EnumerateArray())
        {
            if (detail.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (detail.TryGetProperty("violations", out var violations) && violations.ValueKind == JsonValueKind.Array)
            {
                ReadQuotaViolations(violations, ref daily, ref shortTerm);
            }

            if (retryDelay is null && TryGetString(detail, "retryDelay", out var rawDelay) &&
                TryParseProtobufSeconds(rawDelay, out var parsedDelay))
            {
                retryDelay = parsedDelay;
            }
        }
    }

    private static void ReadQuotaViolations(JsonElement violations, ref bool daily, ref bool shortTerm)
    {
        foreach (var violation in violations.EnumerateArray())
        {
            foreach (var field in ViolationFields)
            {
                if (!TryGetString(violation, field, out var text))
                {
                    continue;
                }

                daily |= DailyRateLimitText().IsMatch(text) || DailyQuotaField().IsMatch(text);
                shortTerm |= ShortRateLimitText().IsMatch(text);
            }
        }
    }

    private static bool TryGetString(JsonElement obj, string name, out string value)
    {
        value = "";
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        try
        {
            value = property.GetString() ?? "";
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool TryParseProtobufSeconds(string raw, out TimeSpan delay)
    {
        delay = default;
        if (raw.Length < 2 || raw[^1] != 's')
        {
            return false;
        }

        if (!double.TryParse(raw.AsSpan(0, raw.Length - 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) ||
            !double.IsFinite(seconds) || seconds <= 0 || seconds > TimeSpan.MaxValue.TotalSeconds)
        {
            return false;
        }

        delay = TimeSpan.FromSeconds(seconds);
        return true;
    }

    [GeneratedRegex(@"(?-i:PerDay)|(?i:(?<![a-z])(?:per[\s_-]?day|requests?\/day|tokens?\/day|daily[\s_-]+(?:limit|quota|allowance|cap|requests?)|rpd|tpd)(?![a-z]))")]
    private static partial Regex DailyRateLimitText();

    [GeneratedRegex(@"(?i:(?<![a-z])daily(?![a-z]))")]
    private static partial Regex DailyQuotaField();

    [GeneratedRegex(@"(?-i:PerMinute|PerSecond)|(?i:(?<![a-z])(?:per[\s_-]?(?:minute|min|second|sec)|requests?\/min(?:ute)?|tokens?\/min(?:ute)?|requests?\/sec(?:ond)?|(?:minute|short[- ]term)[\s_-]+(?:limit|quota|rate)|rpm|tpm|rps)(?![a-z]))")]
    private static partial Regex ShortRateLimitText();
}
