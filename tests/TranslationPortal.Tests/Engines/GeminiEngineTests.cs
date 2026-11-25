using System.Net;
using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

public sealed class GeminiEngineTests
{
    [Fact]
    public async Task TheCloudEngineOffersAllThreeLanguagesAndTheirStockVoicesWithoutAKey()
    {
        using var folder = new ScratchFolder();
        var keys = GeminiKeys.Open(folder.Path, (_, _) => throw new Xunit.Sdk.XunitException("Unexpected provider request."));
        IEngine engine = new GeminiEngine(keys);
        string[] stock =
        [
            "Zephyr", "Puck", "Charon", "Kore", "Fenrir", "Leda", "Orus", "Aoede", "Callirrhoe", "Autonoe",
            "Enceladus", "Iapetus", "Umbriel", "Algieba", "Despina", "Erinome", "Algenib", "Rasalgethi",
            "Laomedeia", "Achernar", "Alnilam", "Schedar", "Gacrux", "Pulcherrima", "Achird", "Zubenelgenubi",
            "Vindemiatrix", "Sadachbia", "Sadaltager", "Sulafat",
        ];

        Assert.Equal(EngineName.Gemini, engine.Name);
        Assert.True(engine.Languages.SetEquals([Language.English, Language.Japanese, Language.MandarinChinese]));
        foreach (var language in engine.Languages)
        {
            Assert.Equal(stock.Order(), engine.Voices(language).Order());
            Assert.Contains(engine.DefaultVoice(language), stock);
        }

        Assert.False(engine.IsReady);
        Assert.NotNull(await engine.Prepare(default));
        Assert.NotNull((await engine.Recognize([0.2f], Language.English, default)).Failure);
        Assert.NotNull((await engine.Translate("Two doors.", Language.English, Language.Japanese, "", [], default)).Failure);
        Assert.NotNull((await engine.Synthesize("Two doors.", Language.English, "Kore", default)).Failure);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.Prepare(cancelled.Token));
    }

    [CurrentUserDpapiTheory]
    [InlineData(HttpStatusCode.OK, GeminiKeyCheckResult.Accepted)]
    [InlineData(HttpStatusCode.ServiceUnavailable, GeminiKeyCheckResult.Unchecked)]
    public async Task EitherSavedMarkReadiesTheEngineAndRemovalTakesItOffline(HttpStatusCode status, GeminiKeyCheckResult check)
    {
        using var folder = new ScratchFolder();
        const string candidate = "synthetic-key";
        var sends = new List<HttpMethod>();
        var keys = GeminiKeys.Open(folder.Path, async (request, cancel) =>
        {
            sends.Add(request.Method);
            Assert.Equal(candidate, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            if (request.Method == HttpMethod.Get)
            {
                Assert.Equal("/v1beta/models", request.RequestUri!.AbsolutePath);
                return new HttpResponseMessage(status) { Content = new StringContent("{}") };
            }

            Assert.Equal("/v1beta/interactions", request.RequestUri!.AbsolutePath);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(cancel));
            Assert.Equal("gemini-3.5-transcribe", json.RootElement.GetProperty("model").GetString());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(GeminiSpeechTests.TextReply("ドア")) };
        });
        IEngine engine = new GeminiEngine(keys);
        var notified = new List<bool>();
        engine.ReadinessChanged += () => notified.Add(engine.IsReady);

        Assert.False(engine.IsReady);
        Assert.Equal(new(check, GeminiKeyChange.Saved), await keys.EnterAsync(candidate));
        Assert.True(engine.IsReady);
        Assert.Null(await engine.Prepare(default));
        Assert.Equal("ドア", (await engine.Recognize([0.2f], Language.Japanese, default)).Value);
        Assert.True(await keys.RemoveAsync());
        Assert.False(engine.IsReady);
        Assert.NotNull(await engine.Prepare(default));
        Assert.NotNull((await engine.Recognize([0.2f], Language.Japanese, default)).Failure);
        Assert.Equal([true, false], notified);
        Assert.Equal([HttpMethod.Get, HttpMethod.Post], sends);
    }
}
