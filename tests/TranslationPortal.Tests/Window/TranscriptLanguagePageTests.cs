using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Each text line of a transcript entry is marked with the language its text is in, taken from the profile its utterance
/// was stamped with (G16, G18), so Mandarin takes Chinese glyph shapes and Japanese Japanese ones while Latin letters keep
/// the interface's face (G4). Through the composed app on stand-ins and the page's files in headless Edge.
/// </summary>
public sealed class TranscriptLanguagePageTests
{
    [Fact]
    public void An_entrys_marks_come_from_its_stamp_and_survive_a_profile_switch_and_a_reload()
    {
        using var rig = new AppRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);

        rig.Hold();
        rig.Steps.EndRecognize("右に敵が二人いる");
        rig.Steps.EndTranslate("Two enemies on the right");
        rig.Steps.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);

        var mandarin = rig.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "");
        Assert.True(rig.Settings.SelectProfile(mandarin.ProfileId!).IsSaved);
        rig.Settle();
        rig.Hold();
        rig.Steps.EndRecognize("右边有两个敌人");
        rig.Steps.EndTranslate("Two enemies on the right");

        var page = Run([.. rig.Sent.Select(Deliver)]);
        AssertMarks(page);

        rig.PageFails();
        var sentBeforeLoad = rig.Sent.Count;
        rig.PageLoaded();
        var resent = rig.Sent.Skip(sentBeforeLoad).ToList();
        Assert.Contains(resent, text => (string?)JsonNode.Parse(text)!["type"] == WindowMessages.EntryType);
        AssertMarks(Run([.. resent.Select(Deliver)]));
    }

    [Fact]
    public void A_marked_line_resolves_to_its_languages_face_after_the_interfaces_latin_faces()
    {
        TranscriptEntry Line(int number, Language recognized, Language translated) =>
            new(number, 3, Direction.Outgoing, "直接 ABC 123", "直接 ABC 123", UtteranceOutcome.Voiced, null, TimeSpan.FromSeconds(1),
                RecognizedLanguage: recognized, TranslatedLanguage: translated);

        var page = Run(
            Deliver(WindowMessages.Entry(Line(1, Language.MandarinChinese, Language.English))),
            Deliver(WindowMessages.Entry(Line(2, Language.Japanese, Language.English))),
            ReadStyle("#entry-1-recognized", "font-family"),
            ReadStyle("#entry-2-recognized", "font-family"),
            ReadStyle("#entry-1-translated", "font-family"),
            ReadStyle("body", "font-family"));

        var mandarin = Faces(page.Styles["#entry-1-recognized font-family"]);
        var japanese = Faces(page.Styles["#entry-2-recognized font-family"]);
        Assert.Equal(["Segoe UI Variable Text", "Segoe UI"], mandarin[..2]);
        Assert.Equal(["Segoe UI Variable Text", "Segoe UI"], japanese[..2]);
        Assert.True(mandarin.IndexOf("Microsoft YaHei UI") is > 1 and var chinese && chinese < Index(mandarin, "Yu Gothic UI"));
        Assert.True(japanese.IndexOf("Yu Gothic UI") is > 1 and var yu && yu < Index(japanese, "Microsoft YaHei UI"));
        Assert.Equal(page.Styles["body font-family"], page.Styles["#entry-1-translated font-family"]);
        Assert.Equal("ja", LangOf(page, "entry-2-recognized"));
        Assert.Equal("en", LangOf(page, "entry-2-translated"));
    }

    private static void AssertMarks(PageRun page)
    {
        Assert.Equal("ja", LangOf(page, "entry-1-recognized"));
        Assert.Equal("en", LangOf(page, "entry-1-translated"));
        Assert.Equal("zh", LangOf(page, "entry-2-recognized"));
        Assert.Equal("en", LangOf(page, "entry-2-translated"));
    }

    // The lang attribute of the element with this id, or null when it has none.
    private static string? LangOf(PageRun page, string id)
    {
        var tag = Regex.Match(page.Dom, $"<\\w+[^>]*\\bid=\"{Regex.Escape(id)}\"[^>]*>");
        Assert.True(tag.Success, $"No element #{id}.");
        var lang = Regex.Match(tag.Value, "\\slang=\"([^\"]*)\"");
        return lang.Success ? lang.Groups[1].Value : null;
    }

    private static List<string> Faces(string family) =>
        [.. family.Split(',').Select(face => face.Trim().Trim('"'))];

    // A face missing from the stack sorts after every face present.
    private static int Index(List<string> faces, string face) => faces.IndexOf(face) is >= 0 and var at ? at : int.MaxValue;
}
