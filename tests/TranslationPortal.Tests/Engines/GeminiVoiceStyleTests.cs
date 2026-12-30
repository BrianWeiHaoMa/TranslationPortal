using System.Net;
using System.Text.Json;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.ScriptedGeminiReplies;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// A voice style reaches Gemini's speech model as the delivery of the one voice, beside the words and never inside them
/// (G18, S11): the text stays the verbatim string the transcript shows, a blank style sends no annotation, a style
/// names no speaker, and a style that is not single-line, well-formed text fails before anything is sent, in a sentence
/// that quotes neither the text nor the style (Composition Engines, R4). Cantonese alone is also asked for by name in the
/// delivery, whatever the style, a blank one included: without that the model was heard to read 你好 in Mandarin (G7, G13).
/// </summary>
public sealed class GeminiVoiceStyleTests
{
    private const string Words = "  Two enemies on the right, watch out.\r\n";

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" \t ")]
    public async Task A_blank_style_sends_the_words_with_no_annotation(string style)
    {
        var part = await SentTextPart(style);

        Assert.Equal(["type", "text"], part.EnumerateObject().Select(property => property.Name));
        Assert.Equal(Words, part.GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_style_rides_as_one_speech_annotation_without_a_speaker_and_the_words_stay_verbatim()
    {
        var part = await SentTextPart("  casual and laid-back  ");

        Assert.Equal(Words, part.GetProperty("text").GetString());
        var annotation = Assert.Single(part.GetProperty("annotations").EnumerateArray());
        Assert.Equal(["type", "style"], annotation.EnumerateObject().Select(property => property.Name));
        Assert.Equal("speech_metadata", annotation.GetProperty("type").GetString());
        Assert.Equal("casual and laid-back", annotation.GetProperty("style").GetString());
        Assert.DoesNotContain("casual", part.GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_style_in_another_writing_system_is_sent_as_written()
    {
        var part = await SentTextPart("のんびりした話し方 😌");

        Assert.Equal("のんびりした話し方 😌", Assert.Single(part.GetProperty("annotations").EnumerateArray()).GetProperty("style").GetString());
    }

    [Theory]
    [InlineData("calm\0voice")]
    [InlineData("casual\nlaid-back")]
    [InlineData("casual\u0007laid-back")]
    [InlineData("casual\tlaid-back")]
    [InlineData("casual\u2028laid-back")]
    [InlineData("casual\u2029laid-back")]
    public async Task A_style_with_a_control_character_fails_before_sending(string style) => await AssertFailsBeforeSending(style);

    // Built here, since a theory's data would carry a lone surrogate as a replacement character.
    [Theory]
    [InlineData(0xD83D, " voice")]
    [InlineData(0xDE0C, "")]
    public async Task A_style_with_an_unpaired_surrogate_fails_before_sending(int surrogate, string after) =>
        await AssertFailsBeforeSending("calm " + (char)surrogate + after);

    private static async Task AssertFailsBeforeSending(string style)
    {
        var voiced = await AProviderThatMustNotBeCalled().Synthesize("Captain M is here.", Language.English, "Kore", default, style);

        Assert.Null(voiced.Value);
        Assert.Equal(FailureCause.EngineError, voiced.Failure?.Cause);
        Assert.DoesNotContain("Captain", voiced.Failure!.Sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("calm", voiced.Failure.Sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("casual", voiced.Failure.Sentence, StringComparison.Ordinal);
    }

    public static TheoryData<string, VoiceSpeed, string> CantoneseDeliveries => new()
    {
        { "", VoiceSpeed.Normal, "Speak in Hong Kong Cantonese" },
        { " \t ", VoiceSpeed.Slowest, "Speak in Hong Kong Cantonese; speaking slowly" },
        { "", VoiceSpeed.Slower, "Speak in Hong Kong Cantonese; speaking slightly slowly" },
        { "", VoiceSpeed.Faster, "Speak in Hong Kong Cantonese; speaking at a brisk pace" },
        { "", VoiceSpeed.Fastest, "Speak in Hong Kong Cantonese; speaking quickly" },
        { " whisper slowly and calmly ", VoiceSpeed.Normal, "whisper slowly and calmly; Speak in Hong Kong Cantonese" },
        { "whisper", VoiceSpeed.Slowest, "whisper; Speak in Hong Kong Cantonese; speaking slowly" },
        { "whisper", VoiceSpeed.Slower, "whisper; Speak in Hong Kong Cantonese; speaking slightly slowly" },
        { "whisper", VoiceSpeed.Faster, "whisper; Speak in Hong Kong Cantonese; speaking at a brisk pace" },
        { "whisper", VoiceSpeed.Fastest, "whisper; Speak in Hong Kong Cantonese; speaking quickly" },
        // The app's own request comes after a style that asks for another language, so the style never has the last word on it.
        { "Speak in Mandarin", VoiceSpeed.Normal, "Speak in Mandarin; Speak in Hong Kong Cantonese" },
        { "用普通话说", VoiceSpeed.Fastest, "用普通话说; Speak in Hong Kong Cantonese; speaking quickly" },
    };

    [Theory]
    [MemberData(nameof(CantoneseDeliveries))]
    public async Task Cantonese_is_asked_for_beside_the_words_whatever_the_style_and_speed(string style, VoiceSpeed speed, string delivery)
    {
        var part = await SentTextPart(style, Language.Cantonese, speed, " 你好\r\n");

        Assert.Equal(" 你好\r\n", part.GetProperty("text").GetString());
        AssertDelivery(delivery, part);
    }

    [Fact]
    public async Task A_Cantonese_voice_sample_asks_for_Cantonese_though_it_gives_no_style_or_speed()
    {
        JsonElement? part = null;
        var speech = SpeechWith(AudioReply(Wave(24_000, [0, 8192])), request => part = TextPart(request));

        var voiced = await speech.Synthesize(DirectionsPart.SampleSentence(Language.Cantonese), Language.Cantonese, "Kore", default);

        Assert.Null(voiced.Failure);
        Assert.Equal(DirectionsPart.SampleSentence(Language.Cantonese), part!.Value.GetProperty("text").GetString());
        AssertDelivery("Speak in Hong Kong Cantonese", part.Value);
    }

    public static TheoryData<Language> OtherLanguages => [.. GeminiCatalogue.Languages.Except([Language.Cantonese]).Order()];

    [Theory]
    [MemberData(nameof(OtherLanguages))]
    public async Task No_other_language_is_asked_for_in_the_delivery(Language language)
    {
        var plain = await SentTextPart("", language, VoiceSpeed.Normal, "你好");
        var paced = await SentTextPart("", language, VoiceSpeed.Slowest, "你好");
        var styled = await SentTextPart(" whisper ", language, VoiceSpeed.Fastest, "你好");

        Assert.All(new[] { plain, paced, styled }, part => Assert.Equal("你好", part.GetProperty("text").GetString()));
        Assert.Equal(["type", "text"], plain.EnumerateObject().Select(property => property.Name));
        AssertDelivery("speaking slowly", paced);
        AssertDelivery("whisper; speaking quickly", styled);
    }

    [CurrentUserDpapiFact]
    public async Task The_engine_boundary_hands_the_style_to_the_speech_request()
    {
        using var folder = new ScratchFolder();
        string? sent = null;
        var keys = GeminiKeys.Open(folder.Path, async (request, cancel) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
            }

            using var json = JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(cancel));
            var part = json.RootElement.GetProperty("input")[0].GetProperty("content")[0];
            Assert.Equal(Words, part.GetProperty("text").GetString());
            sent = Assert.Single(part.GetProperty("annotations").EnumerateArray()).GetProperty("style").GetString();
            return Reply(AudioReply(Wave(24_000, [0, 8192])));
        });
        IEngine engine = new GeminiEngine(keys);
        await keys.EnterAsync("synthetic-key");

        var voiced = await engine.Synthesize(Words, Language.Japanese, "Puck", default, style: " whispering ");

        Assert.Null(voiced.Failure);
        Assert.Equal("whispering", sent);
    }

    private static void AssertDelivery(string delivery, JsonElement part)
    {
        Assert.Equal(["type", "text", "annotations"], part.EnumerateObject().Select(property => property.Name));
        var annotation = Assert.Single(part.GetProperty("annotations").EnumerateArray());
        Assert.Equal(["type", "style"], annotation.EnumerateObject().Select(property => property.Name));
        Assert.Equal("speech_metadata", annotation.GetProperty("type").GetString());
        Assert.Equal(delivery, annotation.GetProperty("style").GetString());
    }

    private static async Task<JsonElement> SentTextPart(
        string style, Language language = Language.English, VoiceSpeed speed = VoiceSpeed.Normal, string words = Words)
    {
        JsonElement? part = null;
        var speech = SpeechWith(AudioReply(Wave(24_000, [0, 8192])), request =>
        {
            Assert.Equal("gemini-3.8-flash-lite-tts", request.GetProperty("model").GetString());
            part = TextPart(request);
        });

        var voiced = await speech.Synthesize(words, language, "Kore", default, style, speed);

        Assert.Null(voiced.Failure);
        return part ?? throw new Xunit.Sdk.XunitException("Nothing was sent.");
    }

    // The request is disposed once sent, so what is read from it is copied.
    private static JsonElement TextPart(JsonElement request)
    {
        var turn = Assert.Single(request.GetProperty("input").EnumerateArray());
        return Assert.Single(turn.GetProperty("content").EnumerateArray()).Clone();
    }
}
