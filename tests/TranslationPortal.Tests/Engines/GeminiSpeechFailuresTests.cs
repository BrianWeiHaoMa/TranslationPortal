using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TranslationPortal.Engines;
using static TranslationPortal.Tests.Support.ScriptedGeminiReplies;

namespace TranslationPortal.Tests.Engines;

public sealed partial class GeminiSpeechTests
{
    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout, "")]
    [InlineData(HttpStatusCode.BadGateway, "<html>502 Bad Gateway</html>")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":{"code":503,"status":"UNAVAILABLE","message":"Example upstream overloaded."}}""")]
    [InlineData(HttpStatusCode.GatewayTimeout, "not JSON")]
    public async Task ServiceAnswerHttpErrorsAreEngineErrorsDistinctFromUnreachableAtEveryStep(HttpStatusCode status, string body)
    {
        var (sends, failures) = await SendAtEveryStep(() => new HttpResponseMessage(status) { Content = new StringContent(body) });

        Assert.Equal(3, sends);
        Assert.All(failures, failure =>
        {
            Assert.Equal(GeminiSpeech.ServiceError, failure);
            Assert.Equal(FailureCause.EngineError, failure!.Cause);
            Assert.DoesNotContain("could not be reached", failure.Sentence, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Example", failure.Sentence, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TransportExceptionsAndRequestTimeoutsRemainProviderUnreachableWithoutRetry(bool timeout)
    {
        var sends = 0;
        var speech = ThroughTransport((_, _) =>
        {
            sends++;
            return Task.FromException<HttpResponseMessage>(timeout
                ? new TaskCanceledException("Example client timeout.")
                : new IOException("Example dropped socket."));
        });

        StepFailure?[] failures =
        [
            (await speech.Recognize([0.2f], Language.English, default)).Failure,
            (await speech.Translate("Synthetic utterance", Language.English, Language.Japanese, "", [], default)).Failure,
            (await speech.Synthesize("Synthetic utterance", Language.English, "Kore", default)).Failure,
        ];

        Assert.Equal(3, sends);
        Assert.All(failures, failure =>
        {
            Assert.Equal(FailureCause.ProviderUnreachable, failure?.Cause);
            Assert.Equal("Gemini could not be reached.", failure!.Sentence);
            Assert.DoesNotContain("Example", failure.Sentence, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>402 Payment Required</body></html>")]
    [InlineData("""{"error":{"code":402,"message":"Example prepayment credits are depleted."}}""")]
    public async Task PaymentRequiredReportsBillingAndCreditInGoogleAiStudioAtEveryStep(string body)
    {
        var (sends, failures) = await SendAtEveryStep(() =>
            new HttpResponseMessage(HttpStatusCode.PaymentRequired) { Content = new StringContent(body) });

        Assert.Equal(3, sends);
        Assert.All(failures, failure =>
        {
            Assert.Equal(GeminiSpeech.PaymentRequired, failure);
            Assert.Equal(FailureCause.EngineError, failure!.Cause);
            Assert.Contains("payment", failure.Sentence, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Google AI Studio", failure.Sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("Example", failure.Sentence, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":403,"status":"PERMISSION_DENIED","message":"Example caller lacks permission."}}""")]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":"permission_denied","message":"Example project blocked."}}""")]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.Forbidden, "<html>403 Forbidden</html>")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"status":"FAILED_PRECONDITION","message":"Example region or billing precondition failed."}}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":"failed_precondition","message":"Example precondition failed."}}""")]
    public async Task PermissionDeniedAndFailedPreconditionReportMissingProjectAccessAtEveryStep(HttpStatusCode status, string body)
    {
        var (sends, failures) = await SendAtEveryStep(() => new HttpResponseMessage(status) { Content = new StringContent(body) });

        Assert.Equal(3, sends);
        Assert.All(failures, failure =>
        {
            Assert.Equal(GeminiSpeech.AccessDenied, failure);
            Assert.Equal(FailureCause.EngineError, failure!.Cause);
            Assert.Contains("access", failure.Sentence, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Google AI Studio", failure.Sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("Example", failure.Sentence, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"status":"INVALID_ARGUMENT","message":"Example bad request."}}""")]
    [InlineData(HttpStatusCode.BadRequest, "")]
    [InlineData(HttpStatusCode.BadRequest, "<html>400 Bad Request</html>")]
    [InlineData(HttpStatusCode.Unauthorized, "")]
    public async Task NonAccessBadRequestAndNonKeyUnauthorizedFallBackToTheStepErrorWithoutThrowing(HttpStatusCode status, string body)
    {
        var (sends, failures) = await SendAtEveryStep(() => new HttpResponseMessage(status) { Content = new StringContent(body) });

        Assert.Equal(3, sends);
        Assert.Equal("Gemini could not recognize the utterance.", failures[0]?.Sentence);
        Assert.Equal("Gemini could not return a complete, speakable translation.", failures[1]?.Sentence);
        Assert.Equal("Gemini could not return a complete speech clip.", failures[2]?.Sentence);
        Assert.All(failures, failure => Assert.Equal(FailureCause.EngineError, failure!.Cause));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"status":"INVALID_ARGUMENT","details":[{"@type":"type.googleapis.com/google.rpc.ErrorInfo","reason":"API_KEY_INVALID","domain":"googleapis.com"}]}}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"status":"INVALID_ARGUMENT","message":"API key expired. Please renew the API key.","details":[{"@type":"type.googleapis.com/google.rpc.ErrorInfo","reason":"API_KEY_EXPIRED","domain":"googleapis.com"}]}}""")]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"code":"authentication","message":"Example expired key."}}""")]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":403,"status":"PERMISSION_DENIED","message":"Your API key was reported as leaked. Please use another API key."}}""")]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":403,"status":"PERMISSION_DENIED","message":"API key not valid. Please pass a valid API key."}}""")]
    public async Task InvalidAndLeakedKeysRemainKeyRejectedAtEveryStep(HttpStatusCode status, string body)
    {
        var (sends, failures) = await SendAtEveryStep(() => new HttpResponseMessage(status) { Content = new StringContent(body) });

        Assert.Equal(3, sends);
        Assert.All(failures, failure => Assert.Equal(FailureCause.KeyRejected, failure?.Cause));
    }

    [Theory]
    [InlineData("""{"error":{"code":"too_many_requests","message":"Rate limit exceeded for model gemini-3.8-flash-lite-tts (limit: 10 requests per day on Free Tier). Please retry in 12h."}}""")]
    [InlineData("""{"error":{"code":429,"status":"RESOURCE_EXHAUSTED","details":[{"@type":"type.googleapis.com/google.rpc.QuotaFailure","violations":[{"quotaId":"GenerateRequestsPerDayPerProjectPerModel-FreeTier"}]}]}}""")]
    [InlineData("""{"error":{"code":429,"status":"RESOURCE_EXHAUSTED","details":[{"@type":"type.googleapis.com/google.rpc.QuotaFailure","violations":[{"quotaMetric":"generativelanguage.googleapis.com/requests_per_day"}]},{"@type":"type.googleapis.com/google.rpc.RetryInfo","retryDelay":"30s"}]}}""")]
    [InlineData("""{"error":{"code":429,"status":"RESOURCE_EXHAUSTED","message":"Daily quota exceeded for Example."}}""")]
    public async Task DailyQuotaTooManyRequestsNamesNextDayAllowanceAtEveryStep(string body)
    {
        var (sends, failures) = await SendAtEveryStep(() =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(body) });

        Assert.Equal(3, sends);
        Assert.All(failures, failure =>
        {
            Assert.Equal(GeminiSpeech.DailyQuotaReached, failure);
            Assert.Equal(FailureCause.EngineError, failure!.Cause);
            Assert.Contains("next day's allowance", failure.Sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("Wait a minute", failure.Sentence, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Example", failure.Sentence, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("""{"error":{"code":"too_many_requests","message":"Rate limit exceeded for model gemini-3.5-flash-lite (limit: 15 requests per minute on Free Tier). Please retry in 42s."}}""", null)]
    [InlineData("""{"error":{"code":429,"status":"RESOURCE_EXHAUSTED","details":[{"@type":"type.googleapis.com/google.rpc.QuotaFailure","violations":[{"quotaId":"GenerateRequestsPerMinutePerProjectPerModel-FreeTier"}]}]}}""", null)]
    [InlineData("""{"error":{"code":429,"status":"RESOURCE_EXHAUSTED","details":[{"@type":"type.googleapis.com/google.rpc.RetryInfo","retryDelay":"45s"}]}}""", null)]
    [InlineData("", 30)]
    public async Task ShortRateLimitTooManyRequestsTellsTheUserToWaitBrieflyAtEveryStep(string body, int? retryAfterSeconds)
    {
        var (sends, failures) = await SendAtEveryStep(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(body) };
            if (retryAfterSeconds is { } seconds)
            {
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
            }

            return response;
        });

        Assert.Equal(3, sends);
        Assert.All(failures, failure =>
        {
            Assert.Equal(GeminiSpeech.ShortRateLimited, failure);
            Assert.Equal(FailureCause.EngineError, failure!.Cause);
            Assert.Contains("Wait a minute", failure.Sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("next day", failure.Sentence, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task ShortHttpDateRetryAfterRelativeToResponseDateUsesTheShortRateLimitSentence()
    {
        var responseDate = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
        var (sends, failures) = await SendAtEveryStep(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("") };
            response.Headers.Date = responseDate;
            response.Headers.RetryAfter = new RetryConditionHeaderValue(responseDate.AddSeconds(30));
            return response;
        });

        Assert.Equal(3, sends);
        Assert.All(failures, failure => Assert.Equal(GeminiSpeech.ShortRateLimited, failure));
    }

    [Fact]
    public async Task LongRetryAfterWithoutDailyWordingStaysUnspecifiedInsteadOfClaimingADailyQuota()
    {
        var (sends, failures) = await SendAtEveryStep(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("") };
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(7200));
            return response;
        });

        Assert.Equal(3, sends);
        Assert.All(failures, failure => Assert.Equal(GeminiSpeech.RateLimited, failure));
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout, "Gemini's service did not answer properly.")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Gemini's service did not answer properly.")]
    [InlineData(HttpStatusCode.PaymentRequired, "Google asked for payment for this Gemini key. Check billing and credit in Google AI Studio.")]
    [InlineData(HttpStatusCode.TooManyRequests, "Gemini's rate limit or daily quota was reached. Wait a minute, wait for the next day's allowance, or check limits in Google AI Studio.")]
    [InlineData(HttpStatusCode.Forbidden, "This Gemini key's Google project does not have access to Gemini. Check the project in Google AI Studio.")]
    public async Task TruncatedErrorBodyStillClassifiesByReceivedHttpStatusThroughHttpClientHeadersRead(HttpStatusCode status, string sentence)
    {
        using var client = new HttpClient(new TruncatedBodyHandler(status));
        var sends = 0;
        var speech = ThroughTransport((request, cancel) =>
        {
            sends++;
            return client.SendAsync(request, CloudTransport.ResponseCompletion, cancel);
        });

        StepFailure?[] failures =
        [
            (await speech.Recognize([0.2f], Language.English, default)).Failure,
            (await speech.Translate("Synthetic utterance", Language.English, Language.Japanese, "", [], default)).Failure,
            (await speech.Synthesize("Synthetic utterance", Language.English, "Kore", default)).Failure,
        ];

        Assert.Equal(3, sends);
        Assert.All(failures, failure => Assert.Equal(new StepFailure(FailureCause.EngineError, sentence), failure));
    }

    private sealed class TruncatedBodyHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new FailingContent() });
    }

    private sealed class FailingContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            Task.FromException(new IOException("Connection closed before error body arrived."));

        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken) =>
            Task.FromException<Stream>(new IOException("Connection closed before error body arrived."));

        protected override bool TryComputeLength(out long length)
        {
            length = 64;
            return true;
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>429 Too Many Requests</html>")]
    [InlineData("""{"error":{"code":429,"status":"RESOURCE_EXHAUSTED","message":"Resource has been exhausted."}}""")]
    [InlineData("""{"error":{"code":429,"message":"Exceeded requests per minute and requests per day."}}""")]
    [InlineData("""{"error":{"code":429,"message":"Rate limit exceeded.\ud800"}}""")]
    public async Task UnspecifiedOrUnparseableTooManyRequestsNamesBothPossibilitiesAtEveryStep(string body)
    {
        var (sends, failures) = await SendAtEveryStep(() =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(body) });

        Assert.Equal(3, sends);
        Assert.All(failures, failure =>
        {
            Assert.Equal(GeminiSpeech.RateLimited, failure);
            Assert.Equal(FailureCause.EngineError, failure!.Cause);
            Assert.Contains("Wait a minute", failure.Sentence, StringComparison.Ordinal);
            Assert.Contains("next day's allowance", failure.Sentence, StringComparison.Ordinal);
        });
    }

    private static async Task<(int Sends, StepFailure?[] Failures)> SendAtEveryStep(Func<HttpResponseMessage> reply)
    {
        const string utterance = "Synthetic utterance about door four";
        var sends = 0;
        var speech = ThroughTransport((_, _) =>
        {
            sends++;
            return Task.FromResult(reply());
        });

        StepFailure?[] failures =
        [
            (await speech.Recognize([0.2f], Language.English, default)).Failure,
            (await speech.Translate(utterance, Language.English, Language.Japanese, "", [], default)).Failure,
            (await speech.Synthesize(utterance, Language.English, "Kore", default)).Failure,
        ];

        Assert.All(failures, failure => Assert.DoesNotContain(utterance, failure?.Sentence ?? "", StringComparison.Ordinal));
        return (sends, failures);
    }
}
