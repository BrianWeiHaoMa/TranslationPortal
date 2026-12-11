using System.Buffers.Binary;
using System.Net;
using System.Text.Json;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Engines;

public sealed class GeminiSpeechTests
{
    [Theory]
    [InlineData(Language.English, "en-US", "Between the two doors.")]
    [InlineData(Language.Japanese, "ja-JP", "二つのドアの間。")]
    [InlineData(Language.MandarinChinese, "cmn-Hans-CN", "在两扇门中间。")]
    public async Task RecognitionSuppliesTheStampedLanguageAndEverySample(Language language, string code, string words)
    {
        var speech = SpeechWith(TextReply(words), request =>
        {
            Assert.Equal("gemini-3.5-transcribe", request.GetProperty("model").GetString());
            var transcription = request.GetProperty("generation_config").GetProperty("transcription_config");
            Assert.Equal(code, Assert.Single(transcription.GetProperty("language_codes").EnumerateArray()).GetString());
            var audio = Assert.Single(request.GetProperty("input").EnumerateArray());
            Assert.Equal("audio", audio.GetProperty("type").GetString());
            Assert.Equal("audio/wav", audio.GetProperty("mime_type").GetString());
            Assert.Equal(Wave(16_000, [-32768, -8192, 0, 0, 16384, 32767]), audio.GetProperty("data").GetBytesFromBase64());
        });

        var result = await speech.Recognize([-1, -0.25f, 0, 0, 0.5f, 1], language, default);
        Assert.Equal(words, result.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \t ")]
    [InlineData("…。")]
    public async Task ACompleteRecognitionWithNoWordsIsNoSpeech(string text)
    {
        var result = await SpeechWith(TextReply(text)).Recognize([0.2f], Language.Japanese, default);
        Assert.Equal(FailureCause.NoSpeech, result.Failure?.Cause);
        Assert.Null(result.Value);
    }

    [Theory]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[]}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output"}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[{"type":"text","text":"Draft."}]},{"type":"processing_result","call_id":"p"},{"type":"model_output","content":[]}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":null},{"type":"processing_result","call_id":"p"},{"type":"model_output","content":[]}]}""")]
    public async Task ACompleteRecognitionWithEmptyModelOutputIsNoSpeech(string reply)
    {
        var sends = 0;
        var result = await SpeechWith(reply, _ => sends++).Recognize([0.2f], Language.English, default);

        Assert.Equal(1, sends);
        Assert.Equal(FailureCause.NoSpeech, result.Failure?.Cause);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task SilenceAndAudioThatWillNotFitNeverSendAnUtterance()
    {
        var speech = AProviderThatMustNotBeCalled();

        var silence = await speech.Recognize([0, 0, 0], Language.English, default);
        // A 40-minute WAV fits the duration limit but exceeds the inline request limit in base64.
        var tooLong = await speech.Recognize(new float[16_000 * 60 * 40], Language.English, default);

        Assert.Equal(FailureCause.NoSpeech, silence.Failure?.Cause);
        Assert.Equal(FailureCause.EngineError, tooLong.Failure?.Cause);
    }

    [Theory]
    [InlineData(Language.English, Language.Japanese, "en", "ja", "右側のドアです。")]
    [InlineData(Language.Japanese, Language.MandarinChinese, "ja", "zh", "在右边的门。")]
    [InlineData(Language.MandarinChinese, Language.English, "zh", "en", "The door on the right.")]
    public async Task TranslationKeepsAllContextAndOrderedTurns(Language from, Language to, string sourceCode, string targetCode, string translation)
    {
        const string text = "Synthetic speech ⟨door⟩";
        var context = new string('文', 1_975) + "\r\nKeep \"Door 4\" <north>.";
        var history = new[]
        {
            new ConversationTurn(Direction.Incoming, "Where is the exit?", null),
            new ConversationTurn(Direction.Outgoing, "あの標識", "That sign"),
            new ConversationTurn(Direction.Incoming, "哪扇门？", "Which door?"),
        };
        var speech = SpeechWith(TextReply(translation), request =>
        {
            Assert.Equal("gemini-3.8-flash", request.GetProperty("model").GetString());
            Assert.True(request.TryGetProperty("system_instruction", out _));
            Assert.False(request.TryGetProperty("tools", out _));
            var data = request.GetProperty("input").GetString()!;
            Assert.Contains("あの標識", data, StringComparison.Ordinal);
            using var input = JsonDocument.Parse(data);
            var prompt = input.RootElement;
            Assert.Equal(sourceCode, prompt.GetProperty("source_language").GetString());
            Assert.Equal(targetCode, prompt.GetProperty("target_language").GetString());
            Assert.Equal(text, prompt.GetProperty("text").GetString());
            Assert.Equal(context, prompt.GetProperty("context").GetString());
            Assert.Collection(prompt.GetProperty("conversation").EnumerateArray(),
                turn => AssertTurn(turn, "incoming", "Where is the exit?", null),
                turn => AssertTurn(turn, "outgoing", "あの標識", "That sign"),
                turn => AssertTurn(turn, "incoming", "哪扇门？", "Which door?"));
        });

        Assert.Equal(translation, (await speech.Translate(text, from, to, context, history, default)).Value);
    }

    [Fact]
    public async Task TranslationReturnsEveryFinalOutputPartAndSkipsEarlierSteps()
    {
        const string reply = """
            {"status":"completed","steps":[
              {"type":"user_input","content":[{"type":"text","text":"Input only."}]},
              {"type":"thought","summary":[{"type":"text","text":"Thought only."}]},
              {"type":"model_output","content":[{"type":"text","text":"Draft."}]},
              {"type":"processing_call","id":"p"},
              {"type":"processing_result","call_id":"p"},
              {"type":"model_output","content":[{"type":"text","text":"  Door 4 "}]},
              {"type":"thought","signature":"opaque"},
              {"type":"model_output"},
              {"type":"model_output","content":[{"type":"text","text":"is "},{"type":"text","text":"open.\r\n"}]},
              {"type":"thought","signature":"opaque"}
            ]}
            """;
        Assert.Equal("  Door 4 is open.\r\n",
            (await SpeechWith(reply).Translate("開いてる", Language.Japanese, Language.English, "", [], default)).Value);
    }

    [Theory]
    [InlineData("Yes. <sigh> Come in.")]
    [InlineData("Yes. <future vocal tag> Come in.")]
    [InlineData("Yes. <short pause> Come in.")]
    [InlineData("  ")]
    [InlineData("Yes.\0Come in.")]
    public async Task ControlsAndBlankOutputCannotBecomeSpeakableText(string words)
    {
        var translated = await SpeechWith(TextReply(words)).Translate("はい", Language.Japanese, Language.English, "", [], default);
        var noSend = AProviderThatMustNotBeCalled();
        var voiced = await noSend.Synthesize(words, Language.English, "Kore", default);

        Assert.Equal(FailureCause.EngineError, translated.Failure?.Cause);
        Assert.Null(translated.Value);
        Assert.Equal(FailureCause.EngineError, voiced.Failure?.Cause);
        Assert.Null(voiced.Value);
    }

    [Theory]
    [InlineData("Hello <sigh> there", "Hello there")]
    [InlineData("<laughs> Okay, let's go.", "Okay, let's go.")]
    [InlineData("Yes. <short pause> <sigh> Come in.", "Yes. Come in.")]
    [InlineData("Door 4 > door 3", "Door 4 door 3")]
    [InlineData("Keep it < 5 amps and > 2 volts.", "Keep it 5 amps and 2 volts.")]
    [InlineData("Yes.\u0007Come in.", "Yes. Come in.")]
    [InlineData("  Right here.\r\nAnd\there.", "  Right here.\r\nAnd\there.")]
    public async Task RecognitionReturnsTheWordsWithoutWhatSynthesisWouldReadAsAControl(string heard, string words)
    {
        var recognized = await SpeechWith(TextReply(heard)).Recognize([0.2f], Language.English, default);
        var voiced = await SpeechWith(AudioReply(Wave(24_000, [0, 8192])), request =>
            Assert.Equal(words, request.GetProperty("input")[0].GetProperty("content")[0].GetProperty("text").GetString()))
            .Synthesize(recognized.Value!, Language.English, "Kore", default);

        Assert.Equal(words, recognized.Value);
        Assert.NotNull(voiced.Value);
    }

    [Theory]
    [InlineData("<sigh>")]
    [InlineData(" <laughs> <sigh> ")]
    [InlineData("\u0001")]
    public async Task ARecognitionHoldingOnlyControlsIsNoSpeech(string heard)
    {
        var recognized = await SpeechWith(TextReply(heard)).Recognize([0.2f], Language.English, default);

        Assert.Equal(FailureCause.NoSpeech, recognized.Failure?.Cause);
        Assert.Null(recognized.Value);
    }

    [Theory]
    [InlineData(Language.English, "en-US", "  Right here, Captain M.\r\n", "Leda")]
    [InlineData(Language.Japanese, "ja-JP", "ドアは右にあります。", "Puck")]
    [InlineData(Language.MandarinChinese, "cmn-CN", "门在右边。", "Aoede")]
    public async Task SynthesisUsesExactWordsAndTheNamedStockVoice(Language language, string code, string words, string voice)
    {
        var speech = SpeechWith(AudioReply(Wave(24_000, [-32768, 0, 8192, 32767], ancillaryChunk: true)), request =>
        {
            Assert.Equal("gemini-3.8-flash-tts", request.GetProperty("model").GetString());
            var turn = Assert.Single(request.GetProperty("input").EnumerateArray());
            Assert.Equal("user_input", turn.GetProperty("type").GetString());
            var part = Assert.Single(turn.GetProperty("content").EnumerateArray());
            Assert.Equal("text", part.GetProperty("type").GetString());
            Assert.Equal(words, part.GetProperty("text").GetString());
            Assert.False(part.TryGetProperty("annotations", out _));
            var spec = Assert.Single(request.GetProperty("generation_config").GetProperty("speech_config").EnumerateArray());
            Assert.Equal(voice, spec.GetProperty("voice").GetString());
            Assert.Equal(code, spec.GetProperty("language").GetString());
            var format = request.GetProperty("response_format");
            Assert.Equal("audio", format.GetProperty("type").GetString());
            Assert.Equal("audio/wav", format.GetProperty("mime_type").GetString());
            Assert.Equal(24_000, format.GetProperty("sample_rate").GetInt32());
        });

        var result = await speech.Synthesize(words, language, voice, default);
        Assert.Null(result.Failure);
        Assert.Equal(24_000, result.Value!.SampleRate);
        Assert.Equal([-1f, 0f, 0.25f, 32767f / 32768], result.Value.Samples);
    }

    [Fact]
    public async Task SynthesisRefusesANameOutsideTheStockCatalogue()
    {
        var speech = AProviderThatMustNotBeCalled();
        var result = await speech.Synthesize("Two doors.", Language.English, "voice_caller", default);
        Assert.Equal(FailureCause.EngineError, result.Failure?.Cause);
    }

    [Fact]
    public async Task SynthesisDecodesTheFinalWaveFromACompletedMultipleBlockReply()
    {
        var first = Convert.ToBase64String(Wave(24_000, [8192, 16384]));
        var last = Convert.ToBase64String(Wave(24_000, [-16384, -8192, 4096]));
        var reply = $$"""
            {"status":"completed","steps":[
              {"type":"model_output","content":[{"type":"audio","data":"{{first}}"}]},
              {"type":"model_output","content":[{"type":"audio","data":"{{last}}"}]}
            ]}
            """;
        var result = await SpeechWith(reply).Synthesize("Two doors.", Language.English, "Kore", default);

        Assert.Null(result.Failure);
        Assert.Equal([-0.5f, -0.25f, 0.125f], result.Value!.Samples);
    }

    [Theory]
    [InlineData("!")]
    [InlineData("AAA=")]
    public async Task AValidLastWaveCannotHideAMalformedAudioBlock(string broken)
    {
        var wave = Convert.ToBase64String(Wave(24_000, [16384]));
        var reply = $$"""
            {"status":"completed","steps":[{"type":"model_output","content":[
              {"type":"audio","data":"{{broken}}"},{"type":"audio","data":"{{wave}}"}
            ]}]}
            """;
        var result = await SpeechWith(reply).Synthesize("Two doors.", Language.English, "Kore", default);

        Assert.Null(result.Value);
        Assert.Equal(FailureCause.EngineError, result.Failure?.Cause);
    }

    [Theory]
    [InlineData("incomplete")]
    [InlineData("failed")]
    [InlineData("in_progress")]
    [InlineData("requires_action")]
    public async Task IncompleteOrBlockedResultsCannotReturnEvenAValidLookingPrefix(string status)
    {
        var text = SpeechWith(TextReply("Valid looking prefix.", status));
        var audio = SpeechWith(AudioReply(Wave(24_000, [16384]), status));

        Assert.Equal(FailureCause.EngineError, (await text.Recognize([0.2f], Language.English, default)).Failure?.Cause);
        Assert.Equal(FailureCause.EngineError, (await text.Translate("はい", Language.Japanese, Language.English, "", [], default)).Failure?.Cause);
        Assert.Equal(FailureCause.EngineError, (await audio.Synthesize("Two doors.", Language.English, "Kore", default)).Failure?.Cause);
    }

    [Theory]
    [InlineData("""{"status":"completed","steps":[]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"thought"}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[]},{"type":"processing_result","call_id":"p"}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":null}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[]},{"type":"model_output","content":null}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":null},{"type":"model_output","content":[]}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":{}}]}""")]
    [InlineData("""{"status":"failed","steps":[{"type":"model_output","content":[]}]}""")]
    [InlineData("""{"status":"incomplete","steps":[{"type":"model_output","content":[]}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[]}],"error":{"code":"blocked"}}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[]}],"continuation_token":"more"}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[{"type":"text","text":"First"},{"type":"text"}]}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[{"type":"text","text":"\uD800"}]}]}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[{"type":"text","text":"Good"}]}],"continuation_token":"more"}""")]
    [InlineData("""{"status":"completed","steps":[{"type":"model_output","content":[{"type":"text","text":"Good"}]}],"error":{"code":"blocked"}}""")]
    [InlineData("""{"status":"completed","steps":[""")]
    public async Task MalformedTextReplyFailsWithoutReturningPartOfIt(string reply)
    {
        var result = await SpeechWith(reply).Recognize([0.2f], Language.English, default);
        Assert.Equal(FailureCause.EngineError, result.Failure?.Cause);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task EmptyModelOutputCannotTranslateOrVoiceAnUtterance()
    {
        const string words = "Two doors.";
        var sends = 0;
        var speech = SpeechWith("""{"status":"completed","steps":[{"type":"model_output","content":[]}]}""", _ => sends++);

        var translation = await speech.Translate(words, Language.English, Language.Japanese, "", [], default);
        Assert.Equal(1, sends);
        var synthesis = await speech.Synthesize(words, Language.English, "Kore", default);
        Assert.Equal(2, sends);

        Assert.Equal(FailureCause.EngineError, translation.Failure?.Cause);
        Assert.Equal(FailureCause.EngineError, synthesis.Failure?.Cause);
        Assert.DoesNotContain(words, translation.Failure!.Sentence, StringComparison.Ordinal);
        Assert.DoesNotContain(words, synthesis.Failure!.Sentence, StringComparison.Ordinal);
        Assert.Null(translation.Value);
        Assert.Null(synthesis.Value);
    }

    [Fact]
    public async Task BadAudioYieldsNoPlayableFragment()
    {
        var whole = Wave(24_000, [1234, 5678]);
        var badBlock = (byte[])whole.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(badBlock.AsSpan(40), 3);
        string[] replies =
        [
            AudioReply(whole[..^1]),
            AudioReply(badBlock),
            AudioReply(Wave(24_000, [0, 0])),
            AudioReply(Wave(24_000, [])),
            AudioReply(Wave(16_000, [1, 2])),
            AudioReply(Wave(24_000, [1, 2], channels: 2)),
            AudioReply(whole, mime: "audio/l16"),
            AudioReply([0x00, 0x40, 0x00, 0x40]),
            """{"status":"completed","steps":[{"type":"model_output","content":[{"type":"audio","mime_type":"audio/wav","data":"not base64"}]}]}""",
        ];
        foreach (var reply in replies)
        {
            var result = await SpeechWith(reply).Synthesize("Two doors.", Language.English, "Kore", default);
            Assert.Equal(FailureCause.EngineError, result.Failure?.Cause);
            Assert.Null(result.Value);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"details":[{"@type":"type.googleapis.com/google.rpc.ErrorInfo","domain":"googleapis.com","reason":"API_KEY_INVALID"}]}}""", FailureCause.KeyRejected)]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"code":"authentication","message":"Example expired key diagnostic."}}""", FailureCause.KeyRejected)]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"message":"Your API key was reported as leaked. Please use another API key."}}""", FailureCause.KeyRejected)]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"message":"Example private provider sentence."}}""", FailureCause.EngineError)]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":"authentication","message":"Example mismatched status."}}""", FailureCause.EngineError)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, """{"error":{"message":"Example oversized request."}}""", FailureCause.EngineError)]
    [InlineData(HttpStatusCode.TooManyRequests, "not JSON", FailureCause.EngineError)]
    [InlineData(HttpStatusCode.NotFound, """{"error":{"message":"Example model missing."}}""", FailureCause.EngineError)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "not JSON", FailureCause.ProviderUnreachable)]
    [InlineData(HttpStatusCode.GatewayTimeout, "not JSON", FailureCause.ProviderUnreachable)]
    [InlineData(HttpStatusCode.TemporaryRedirect, "not JSON", FailureCause.EngineError)]
    public async Task AnHttpFailureIsClassifiedWithoutRetryOrProviderText(HttpStatusCode status, string body, FailureCause cause)
    {
        var sends = 0;
        var speech = ThroughTransport((_, _) =>
        {
            sends++;
            var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
            response.Headers.Location = new Uri("https://example.invalid/next");
            return Task.FromResult(response);
        });

        var result = await speech.Translate("Synthetic utterance", Language.English, Language.Japanese, "", [], default);
        Assert.Equal(1, sends);
        Assert.Equal(cause, result.Failure?.Cause);
        Assert.DoesNotContain(body, result.Failure!.Sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("Example", result.Failure.Sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("Synthetic utterance", result.Failure.Sentence, StringComparison.Ordinal);
    }

    // Gemini answers an exhausted rate limit or quota with 429 RESOURCE_EXHAUSTED, and a model it does not serve with 404.
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "Gemini's rate limit or quota was reached. Wait a minute, or raise the quota in Google AI Studio.")]
    [InlineData(HttpStatusCode.NotFound, "Gemini no longer serves a model this version of TranslationPortal uses. Update TranslationPortal.")]
    public async Task ARateLimitAndARetiredModelAreEngineErrorsWithTheirOwnSentenceAtEveryStep(HttpStatusCode status, string sentence)
    {
        const string utterance = "Synthetic utterance about door four";
        var body = JsonSerializer.Serialize(new { error = new { code = (int)status, message = "Example provider text quoting: " + utterance } });
        var sends = 0;
        var speech = ThroughTransport((_, _) =>
        {
            sends++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        });

        StepFailure?[] failures =
        [
            (await speech.Recognize([0.2f], Language.English, default)).Failure,
            (await speech.Translate(utterance, Language.English, Language.Japanese, "", [], default)).Failure,
            (await speech.Synthesize(utterance, Language.English, "Kore", default)).Failure,
        ];

        Assert.Equal(3, sends);
        Assert.All(failures, failure => Assert.Equal(new StepFailure(FailureCause.EngineError, sentence), failure));
    }

    [Fact]
    public async Task NetworkLossFailsOnceAndTheNextStepCanSucceed()
    {
        var sends = 0;
        var speech = ThroughTransport((_, _) =>
        {
            sends++;
            if (sends == 1)
            {
                throw new HttpRequestException("Example private network diagnostic.");
            }

            return Task.FromResult(Reply(TextReply("言葉")));
        });

        var offline = await speech.Recognize([0.2f], Language.Japanese, default);
        Assert.Equal(FailureCause.ProviderUnreachable, offline.Failure?.Cause);
        Assert.DoesNotContain("Example", offline.Failure!.Sentence, StringComparison.Ordinal);
        Assert.Equal(1, sends);
        Assert.Equal("言葉", (await speech.Recognize([0.2f], Language.Japanese, default)).Value);
        Assert.Equal(2, sends);
    }

    [Fact]
    public async Task AbandonmentPreventsDispatchAndDiscardsAnOtherwiseValidLateReply()
    {
        using var abandon = new CancellationTokenSource();
        var sent = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var speech = ThroughTransport((_, token) =>
        {
            sent.SetResult(token);
            return reply.Task;
        });

        var active = speech.Synthesize("Two doors.", Language.English, "Kore", abandon.Token);
        Assert.Same(sent.Task, await Task.WhenAny(sent.Task, active));
        var transportToken = await sent.Task;
        abandon.Cancel();
        Assert.True(transportToken.IsCancellationRequested);
        reply.SetResult(Reply(AudioReply(Wave(24_000, [16384]))));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => active);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => speech.Translate("Two doors.", Language.English, Language.Japanese, "", [], abandon.Token));
    }

    internal static string TextReply(string text, string status = "completed") =>
        JsonSerializer.Serialize(new
        {
            status,
            steps = new[] { new { type = "model_output", content = new[] { new { type = "text", text } } } },
        });

    private static string AudioReply(byte[] wave, string status = "completed", string mime = "audio/wav") =>
        JsonSerializer.Serialize(new
        {
            status,
            steps = new[] { new { type = "model_output", content = new[] { new { type = "audio", mime_type = mime, data = wave } } } },
        });

    private static HttpResponseMessage Reply(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static GeminiSpeech SpeechWith(string body, Action<JsonElement>? inspect = null) =>
        ThroughTransport(async (request, cancel) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/interactions", request.RequestUri!.AbsoluteUri);
            Assert.Equal("application/json", request.Content!.Headers.ContentType?.MediaType);
            using var json = JsonDocument.Parse(await request.Content.ReadAsByteArrayAsync(cancel));
            Assert.False(json.RootElement.GetProperty("store").GetBoolean());
            Assert.False(json.RootElement.TryGetProperty("previous_interaction_id", out _));
            inspect?.Invoke(json.RootElement);
            return Reply(body);
        });

    private static GeminiSpeech ThroughTransport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) =>
        new(async (method, resource, content, cancel) =>
        {
            using var request = GeminiTransport.CreateRequest(method, resource, "synthetic-key");
            request.Content = content();
            return await GeminiTransport.SendAsync(request, cancel, reply);
        });

    private static GeminiSpeech AProviderThatMustNotBeCalled() =>
        new((_, _, _, _) => throw new Xunit.Sdk.XunitException("Unexpected provider request."));

    private static void AssertTurn(JsonElement turn, string direction, string recognized, string? translated)
    {
        Assert.Equal(direction, turn.GetProperty("direction").GetString());
        Assert.Equal(recognized, turn.GetProperty("recognized_text").GetString());
        Assert.Equal(translated, turn.GetProperty("translated_text").GetString());
    }

    private static byte[] Wave(int sampleRate, short[] samples, bool ancillaryChunk = false, short channels = 1)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write("RIFF"u8);
        writer.Write(36 + (ancillaryChunk ? 10 : 0) + 2 * samples.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        if (ancillaryChunk)
        {
            writer.Write("JUNK"u8);
            writer.Write(1);
            writer.Write((short)0);
        }

        writer.Write("data"u8);
        writer.Write(samples.Length * 2);
        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        return bytes.ToArray();
    }
}
