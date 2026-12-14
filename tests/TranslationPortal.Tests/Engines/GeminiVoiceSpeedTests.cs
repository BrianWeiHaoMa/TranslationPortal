using System.Net;
using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.ScriptedGeminiReplies;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// Gemini's speech model takes no numeric speed, so a non-normal voice speed reaches it as part of the delivery style,
/// after the profile's own voice style, beside the words and never inside them (Composition Engines, G16, G18, S11): the
/// normal speed adds nothing, and the text stays the verbatim string the transcript shows at every speed.
/// </summary>
public sealed class GeminiVoiceSpeedTests
{
    private const string Words = "  Two enemies on the right, watch out.\r\n";

    public static TheoryData<VoiceSpeed, string> Paces => new()
    {
        { VoiceSpeed.Slowest, "speaking slowly" },
        { VoiceSpeed.Slower, "speaking slightly slowly" },
        { VoiceSpeed.Faster, "speaking at a brisk pace" },
        { VoiceSpeed.Fastest, "speaking quickly" },
    };

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task The_normal_speed_with_no_style_sends_the_words_with_no_annotation(string style)
    {
        var part = await SentTextPart(style, VoiceSpeed.Normal);

        Assert.Equal(["type", "text"], part.EnumerateObject().Select(property => property.Name));
        Assert.Equal(Words, part.GetProperty("text").GetString());
    }

    [Fact]
    public async Task The_normal_speed_leaves_a_style_as_it_is()
    {
        var part = await SentTextPart(" warm ", VoiceSpeed.Normal);

        Assert.Equal("warm", Assert.Single(part.GetProperty("annotations").EnumerateArray()).GetProperty("style").GetString());
    }

    [Theory]
    [MemberData(nameof(Paces))]
    public async Task Another_speed_with_no_style_sends_its_pace_alone_and_the_words_stay_verbatim(VoiceSpeed speed, string pace)
    {
        var part = await SentTextPart(" \t ", speed);

        Assert.Equal(Words, part.GetProperty("text").GetString());
        var annotation = Assert.Single(part.GetProperty("annotations").EnumerateArray());
        Assert.Equal(["type", "style"], annotation.EnumerateObject().Select(property => property.Name));
        Assert.Equal("speech_metadata", annotation.GetProperty("type").GetString());
        Assert.Equal(pace, annotation.GetProperty("style").GetString());
    }

    [Theory]
    [MemberData(nameof(Paces))]
    public async Task Another_speed_with_a_style_follows_the_style_and_the_words_stay_verbatim(VoiceSpeed speed, string pace)
    {
        var part = await SentTextPart("  casual and laid-back ", speed);

        Assert.Equal(Words, part.GetProperty("text").GetString());
        Assert.Equal(
            $"casual and laid-back; {pace}", Assert.Single(part.GetProperty("annotations").EnumerateArray()).GetProperty("style").GetString());
    }

    [Fact]
    public async Task A_speed_that_is_not_offered_fails_before_sending()
    {
        var voiced = await AProviderThatMustNotBeCalled().Synthesize("Captain M is here.", Language.English, "Kore", default, "", (VoiceSpeed)85);

        Assert.Null(voiced.Value);
        Assert.Equal(FailureCause.EngineError, voiced.Failure?.Cause);
    }

    [CurrentUserDpapiFact]
    public async Task The_engine_boundary_hands_the_speed_to_the_speech_request()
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

        var voiced = await engine.Synthesize(Words, Language.Japanese, "Puck", default, style: "whispering", speed: VoiceSpeed.Slowest);

        Assert.Null(voiced.Failure);
        Assert.Equal("whispering; speaking slowly", sent);
    }

    private static async Task<JsonElement> SentTextPart(string style, VoiceSpeed speed)
    {
        JsonElement? part = null;
        var speech = SpeechWith(AudioReply(Wave(24_000, [0, 8192])), request =>
        {
            var turn = Assert.Single(request.GetProperty("input").EnumerateArray());
            part = Assert.Single(turn.GetProperty("content").EnumerateArray()).Clone();
        });

        var voiced = await speech.Synthesize(Words, Language.English, "Kore", default, style, speed);

        Assert.Null(voiced.Failure);
        return part ?? throw new Xunit.Sdk.XunitException("Nothing was sent.");
    }
}
