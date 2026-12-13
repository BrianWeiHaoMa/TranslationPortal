using System.Net;
using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.ScriptedGeminiReplies;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// A voice style reaches Gemini's speech model as the delivery of the one voice, beside the words and never inside them
/// (G18, S11): the text stays the verbatim string the transcript shows, a blank style sends no annotation, a style
/// names no speaker, and a style that is not single-line, well-formed text fails before anything is sent, in a sentence
/// that quotes neither the text nor the style (Composition Engines, R4).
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

    private static async Task<JsonElement> SentTextPart(string style)
    {
        JsonElement? part = null;
        var speech = SpeechWith(AudioReply(Wave(24_000, [0, 8192])), request =>
        {
            Assert.Equal("gemini-3.8-flash-lite-tts", request.GetProperty("model").GetString());
            var turn = Assert.Single(request.GetProperty("input").EnumerateArray());
            part = Assert.Single(turn.GetProperty("content").EnumerateArray()).Clone();
        });

        var voiced = await speech.Synthesize(Words, Language.English, "Kore", default, style);

        Assert.Null(voiced.Failure);
        return part ?? throw new Xunit.Sdk.XunitException("Nothing was sent.");
    }
}
