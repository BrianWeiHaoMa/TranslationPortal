using System.Net;
using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

public sealed class GeminiKeyCheckTests
{
    internal const string InvalidKey = """
        {"error":{"code":400,"status":"INVALID_ARGUMENT","details":[
          {"@type":"type.googleapis.com/google.rpc.ErrorInfo","reason":"API_KEY_INVALID","domain":"googleapis.com"}
        ]}}
        """;
    private const string InvalidKeyMessage = """
        {"error":{"message":"API key not valid. Please pass a valid API key."}}
        """;

    [Fact]
    public async Task TheEnteredKeyGoesOnlyInTheHeaderOfOneModelListRequest()
    {
        using var folder = new ScratchFolder();
        const string candidate = "example-credential-for-request-test";
        var reject = Reply(HttpStatusCode.BadRequest, InvalidKey);
        var requests = 0;
        var keys = GeminiKeys.Open(folder.Path, async (request, cancel) =>
        {
            requests++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models", request.RequestUri!.AbsoluteUri);
            Assert.Equal(HttpVersion.Version11, request.Version);
            Assert.Equal(HttpVersionPolicy.RequestVersionExact, request.VersionPolicy);
            Assert.NotNull(request.Content);
            Assert.Empty(await request.Content.ReadAsByteArrayAsync(cancel));
            var header = Assert.Single(request.Headers);
            Assert.Equal("x-goog-api-key", header.Key, ignoreCase: true);
            Assert.Equal(candidate, Assert.Single(header.Value));
            Assert.DoesNotContain(candidate, request.ToString(), StringComparison.Ordinal);
            return await reject(request, cancel);
        });

        Assert.Equal(new(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged), await keys.EnterAsync(candidate));
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task ASuccessfulProviderResponseIsAccepted() => Assert.Equal(
        GeminiKeyCheckResult.Accepted, await CloudKeyCheck.CheckAsync(GeminiProvider.Keys, "example-key", Reply(HttpStatusCode.OK, "")));

    [Fact]
    public async Task OpeningReadingAndRemovingDoNotCheckAKey()
    {
        using var folder = new ScratchFolder();
        var keys = GeminiKeys.Open(folder.Path, (_, _) => throw new InvalidOperationException("Unexpected request."));

        Assert.False(keys.Status.IsStored);
        Assert.True(await keys.RemoveAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, InvalidKey)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"status":"INVALID_ARGUMENT","message":"API key expired. Please renew the API key.","details":[{"@type":"type.googleapis.com/google.rpc.ErrorInfo","reason":"API_KEY_EXPIRED","domain":"googleapis.com"}]}}""")]
    [InlineData(HttpStatusCode.BadRequest, InvalidKeyMessage)]
    [InlineData(HttpStatusCode.Forbidden, InvalidKeyMessage)]
    [InlineData(HttpStatusCode.Forbidden, "{\"error\":{\"message\":\"Your API key was reported as leaked. Please use another API key.\"}}")]
    public async Task ExplicitRejectionOfTheCredentialIsReported(HttpStatusCode status, string body)
    {
        using var folder = new ScratchFolder();
        var keys = GeminiKeys.Open(folder.Path, Reply(status, body));

        Assert.Equal(new(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged), await keys.EnterAsync("example-key"));
        Assert.False(keys.Status.IsStored);
        Assert.False(GeminiKeys.Open(folder.Path).Status.IsStored);
        Assert.Empty(Directory.EnumerateFiles(folder.Path));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "{\"error\":{\"status\":\"RESOURCE_EXHAUSTED\"}}")]
    [InlineData(HttpStatusCode.Forbidden, "{\"error\":{\"status\":\"PERMISSION_DENIED\"}}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"status\":\"INVALID_ARGUMENT\"}}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"API_KEY_INVALID\"}}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"details\":[{\"@type\":\"type.googleapis.com/google.rpc.ErrorInfo\",\"reason\":\"API_KEY_INVALID\",\"domain\":\"other.invalid\"}]}}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"details\":[{\"@type\":\"type.googleapis.com/google.rpc.LocalizedMessage\",\"reason\":\"API_KEY_INVALID\",\"domain\":\"googleapis.com\"}]}}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"details\":[null,{\"reason\":123}]}}")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"message":"API key not valid. Please pass a valid API key.\ud800"}}""")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "non-JSON service error")]
    [InlineData(HttpStatusCode.Redirect, "")]
    public async Task OtherResponsesAreUnchecked(HttpStatusCode status, string body)
    {
        var result = await CloudKeyCheck.CheckAsync(GeminiProvider.Keys, "example-key", Reply(status, body));
        Assert.Equal(GeminiKeyCheckResult.Unchecked, result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NoProviderAnswerIsUncheckedWithoutRetry(bool timeout)
    {
        var requests = 0;
        var result = await CloudKeyCheck.CheckAsync(GeminiProvider.Keys, "example-key", (_, _) =>
        {
            requests++;
            return Task.FromException<HttpResponseMessage>(timeout
                ? new TaskCanceledException("Synthetic timeout.")
                : new HttpRequestException("Synthetic connection failure."));
        });

        Assert.Equal(GeminiKeyCheckResult.Unchecked, result);
        Assert.Equal(1, requests);
    }

    [Fact]
    public void TheProviderTransportFollowsTheSystemProxyWithoutRedirectsOrCookiesAndRecyclesIdleConnectionsAfterTwentySeconds()
    {
        Assert.Equal((false, true, false, false), CloudTransport.ConnectionOptions);
        Assert.Equal(TimeSpan.FromSeconds(20), CloudTransport.PooledConnectionIdleTimeout);
        Assert.Equal(TimeSpan.FromSeconds(100), CloudTransport.StepTimeout);
        Assert.Equal(HttpCompletionOption.ResponseHeadersRead, CloudTransport.ResponseCompletion);
    }

    [Theory]
    [InlineData("//elsewhere.invalid/v1beta/models")]
    [InlineData("http://generativelanguage.googleapis.com/v1beta/models")]
    [InlineData("https://generativelanguage.googleapis.com:8443/v1beta/models")]
    [InlineData("https://generativelanguage.googleapis.com.elsewhere.invalid/v1beta/models")]
    [InlineData("https://somebody@generativelanguage.googleapis.com/v1beta/models")]
    public void ARequestCannotCarryTheKeyToAnotherAuthority(string resource)
    {
        Assert.Throws<ArgumentException>(() => CloudTransport.CreateRequest(GeminiProvider.Keys, HttpMethod.Get, resource, "example-key"));
    }

    [Theory]
    [InlineData("https://elsewhere.invalid/v1beta/models", null)]
    [InlineData("https://generativelanguage.googleapis.com/v1beta/models", "elsewhere.invalid")]
    public async Task SendChecksTheFinalAuthorityBeforeDispatch(string url, string? hostOverride)
    {
        using var request = CloudTransport.CreateRequest(GeminiProvider.Keys, HttpMethod.Get, "models", "example-key");
        request.RequestUri = new Uri(url);
        request.Headers.Host = hostOverride;

        await Assert.ThrowsAsync<ArgumentException>(() => CloudTransport.SendAsync(GeminiProvider.Keys, request, default,
            (_, _) => throw new InvalidOperationException("Unexpected dispatch.")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("example\r\nInjected: header")]
    [InlineData("example\0key")]
    public async Task TextThatCannotBeAnApiKeyHeaderDoesNotSendOrStore(string input)
    {
        using var folder = new ScratchFolder();
        var keys = GeminiKeys.Open(folder.Path, (_, _) => throw new InvalidOperationException("Unexpected request."));

        Assert.Equal(new(GeminiKeyCheckResult.InvalidEntry, GeminiKeyChange.Unchanged), await keys.EnterAsync(input));
        Assert.False(GeminiKeys.Open(folder.Path).Status.IsStored);
    }

    [Theory]
    [InlineData("x", null)]
    [InlineData("abcd", null)]
    [InlineData("abcde", "bcde")]
    public void StatusContainsAtMostTheLastFourCharacters(string candidate, string? ending)
    {
        var status = GeminiKeyStatus.Saved(candidate, isChecked: true);
        Assert.Equal(ending, status.LastFour);
        if (ending is not null)
        {
            Assert.DoesNotContain(candidate, JsonSerializer.Serialize(status), StringComparison.Ordinal);
        }
    }

    internal static Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Reply(HttpStatusCode status, string body) =>
        (_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
}
