using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

public sealed class TranscriptReadingsTests
{
    private static readonly TranscriptReadings Readings = new(AppContext.BaseDirectory);

    private static List<(string Text, string? Reading)> Read(string text, Language language)
    {
        var pieces = Readings.Read(text, language);
        // Display alone: the pieces join back to the text exactly.
        Assert.Equal(text, string.Concat(pieces.Select(piece => piece.Text)));
        return [.. pieces.Select(piece => (piece.Text, piece.Reading))];
    }

    private static List<(string Text, string? Reading)> Annotated(string text, Language language) =>
        [.. Read(text, language).Where(piece => piece.Reading is not null)];

    [Fact]
    public void Japanese_takes_hiragana_over_each_kanji_run_and_none_over_kana_or_its_okurigana()
    {
        Assert.Equal([("右", "みぎ"), ("敵", "てき"), ("二人", "ふたり")], Annotated("右に敵が二人いる、気をつけて", Language.Japanese).Take(3));
        Assert.Equal([("建物", "たてもの"), ("入", "はい")], Annotated("建物に入った", Language.Japanese));
        Assert.Contains(("気", "き"), Annotated("右に敵が二人いる、気をつけて", Language.Japanese));
        Assert.Empty(Annotated("ありがとう、オッケー! OK 123", Language.Japanese));
    }

    [Fact]
    public void Japanese_readings_write_long_vowels_as_kana_rather_than_the_pronunciation_mark()
    {
        Assert.Equal([("東京", "とうきょう")], Annotated("東京", Language.Japanese));
        Assert.Equal([("先生", "せんせい")], Annotated("先生", Language.Japanese));
        Assert.Equal([("大", "おお")], Annotated("大きい", Language.Japanese));
        Assert.Equal([("頬張", "ほおば")], Annotated("頬張る", Language.Japanese));
        Assert.Equal([("炎", "ほのお")], Annotated("炎", Language.Japanese));
        Assert.DoesNotContain(Read("今日は東京で先生に会った", Language.Japanese), piece => piece.Reading?.Contains('ー', StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Mandarin_takes_tone_marked_pinyin_over_each_hanzi_resolving_polyphones_by_phrase()
    {
        Assert.Equal([("你", "nǐ"), ("好", "hǎo")], Annotated("你好!", Language.MandarinChinese));
        Assert.Equal([("银", "yín"), ("行", "háng")], Annotated("银行", Language.MandarinChinese));
        Assert.Equal([("行", "xíng"), ("走", "zǒu")], Annotated("行走", Language.MandarinChinese));
        Assert.Equal([("绿", "lǜ"), ("的", "de")], Annotated("绿的", Language.MandarinChinese));
        Assert.Empty(Annotated("OK, 123。", Language.MandarinChinese));
    }

    [Theory]
    [InlineData("hao3", "hǎo")]
    [InlineData("lv4", "lǜ")]
    [InlineData("nve4", "nüè")]
    [InlineData("gou3", "gǒu")]
    [InlineData("gui4", "guì")]
    [InlineData("liu2", "liú")]
    [InlineData("er2", "ér")]
    [InlineData("n2", "ń")]
    [InlineData("ma5", "ma")]
    public void A_tone_numbered_syllable_is_written_with_its_mark(string numbered, string marked) =>
        Assert.Equal(marked, TranscriptReadings.ToneMarked(numbered));

    [Fact]
    public void Cantonese_and_other_languages_take_no_readings()
    {
        Assert.Equal([("你好", null)], Read("你好", Language.Cantonese));
        Assert.Equal([("東京", null)], Read("東京", Language.Korean));
    }

    [Fact]
    public void Without_the_engine_host_file_a_text_stays_whole_and_nothing_throws()
    {
        using var scratch = new ScratchFolder();
        var readings = new TranscriptReadings(scratch.Path);
        Assert.Equal([new ReadingPiece("建物に入った", null)], readings.Read("建物に入った", Language.Japanese));
        Assert.Equal([new ReadingPiece("银行", null)], readings.Read("银行", Language.MandarinChinese));

        File.WriteAllText(Path.Combine(scratch.Path, "TranslationPortal.EngineHost.dll"), "not an assembly");
        Assert.Equal([new ReadingPiece("银行", null)], new TranscriptReadings(scratch.Path).Read("银行", Language.MandarinChinese));
    }

    [Fact]
    public async Task A_request_is_answered_with_its_pieces_by_id_and_anything_else_is_refused()
    {
        var intents = new TranscriptReadingIntents(AppContext.BaseDirectory);
        Assert.Equal(0, intents.TextsRead);
        var sent = new List<string>();

        var answer = await intents.Ask(7, new Intent(TranscriptReadingIntents.ReadName, new Dictionary<string, string> { ["language"] = "zh", ["text"] = "你好" }), sent.Add)
            .WaitAsync(EventWait.Limit);

        Assert.True(answer.Accepted);
        var message = Assert.Single(sent);
        var json = JsonNode.Parse(message)!.AsObject();
        Assert.Equal(["type", "id", "pieces"], json.Select(pair => pair.Key));
        Assert.Equal((TranscriptReadingIntents.ReadingsType, 7L), (json["type"]!.GetValue<string>(), json["id"]!.GetValue<long>()));
        Assert.Equal("[[\"你\",\"nǐ\"],[\"好\",\"hǎo\"]]", json["pieces"]!.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));

        foreach (var arguments in new Dictionary<string, string>[]
        {
            new() { ["language"] = "yue", ["text"] = "你好" },
            new() { ["language"] = "en", ["text"] = "hello" },
            new() { ["text"] = "你好" },
            new() { ["language"] = "zh" },
            new() { ["language"] = "zh", ["text"] = "" },
            new() { ["language"] = "zh", ["text"] = new string('好', TranscriptReadingIntents.MaxTextLength + 1) },
            new() { ["language"] = "zh", ["text"] = "你好", ["number"] = "1" },
        })
        {
            var refused = intents.Ask(8, new Intent(TranscriptReadingIntents.ReadName, arguments), sent.Add);
            Assert.True(refused.IsCompleted);
            Assert.False((await refused).Accepted);
        }

        // Asked by a page that has since gone: passed over unread, with nothing sent.
        var gone = await intents.Ask(9, new Intent(TranscriptReadingIntents.ReadName, new Dictionary<string, string> { ["language"] = "ja", ["text"] = "建物" }), sent.Add, () => false)
            .WaitAsync(EventWait.Limit);
        Assert.False(gone.Accepted);

        Assert.Single(sent);
        Assert.Equal(1, intents.TextsRead);
    }

    [Theory]
    [InlineData(EngineName.Local)]
    [InlineData(EngineName.Gemini)]
    public void Readings_asked_while_an_utterance_is_on_its_way_leave_what_is_voiced_shown_and_remembered_as_said(EngineName engine)
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        var english = app.Settings.CreateProfile("English – Japanese", Language.English, Language.Japanese, "");
        Assert.True(app.Settings.SelectProfile(english.ProfileId!).IsSaved);
        app.PageLoaded();
        if (engine == EngineName.Gemini)
        {
            // Gemini ready and chosen, the local engine with nothing to serve: readings come from the host's file alone.
            app.Gemini.SetReady(true);
            app.Local.SetReady(false);
            Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            app.Settle();
        }

        Assert.True((bool)app.PageAsks("translating", id: 902)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("Two enemies on the right");
        app.Steps.EndTranslate("右に敵が二人いる");

        var answer = app.PageAsks(903, TranscriptReadingIntents.ReadName, new JsonObject { ["language"] = "ja", ["text"] = "右に敵が二人いる" });

        Assert.True((bool)answer["accepted"]!);
        var readings = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Single(message => (string?)message["type"] == TranscriptReadingIntents.ReadingsType && (long)message["id"]! == 903);
        Assert.Contains(readings["pieces"]!.AsArray(), piece => (string?)piece![0] == "敵" && (string?)piece[1] == "てき");
        var synthesis = app.Steps.EndSynthesize();
        Assert.Equal(("右に敵が二人いる", Language.Japanese), (synthesis.Text, synthesis.Language));
        Assert.Contains((engine == EngineName.Gemini ? app.Gemini : app.Local).Steps, step => step.Given == (object)synthesis);
        if (engine == EngineName.Gemini)
        {
            Assert.Equal(0, app.Local.PreparationCount);
        }
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(("voiced", "右に敵が二人いる"), ((string?)app.Entry(1)["outcome"], (string?)app.Entry(1)["translated"]));
        var context = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject()).Last(message => (string?)message["type"] == ConversationContextMessages.ContextType);
        Assert.Equal("右に敵が二人いる", (string?)Assert.Single(context["items"]!.AsArray())!["translatedText"]);
    }
}
