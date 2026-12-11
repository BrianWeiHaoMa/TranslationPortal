using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The transcript in the page (G18, G19, Composition Window): entries whole by number and revision, shown exactly as
/// sent and acknowledged only once shown; each outcome told apart, the delay once voicing starts, a failure's cause;
/// and the cancel control (G12). Through the app's composition on stand-ins and the page's files in headless Edge.
/// </summary>
public sealed class TranscriptPageTests
{
    private const int CableRate = 48_000;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void The_translated_text_shown_is_exactly_the_string_given_to_synthesize_markup_and_all()
    {
        const string recognized = "右に敵が二人いる、気をつけて 🎯";
        const string translated = "<b>5 < 6 & \"7\"</b> 二人 😀";
        using var rig = Translating();

        rig.Hold();
        rig.Steps.EndRecognize(recognized);
        rig.Steps.EndTranslate(translated);
        var synthesized = rig.Steps.EndSynthesize();
        var page = Run([.. rig.Sent.Select(Deliver)]);

        Assert.Equal(translated, synthesized.Text);
        Assert.Equal(recognized, page.TextOf("entry-1-recognized"));
        Assert.Equal(translated, page.TextOf("entry-1-translated"));
        Assert.DoesNotContain("<b>", page.Dom, StringComparison.Ordinal);
    }

    [Fact]
    public void The_page_acknowledges_a_revision_only_once_the_document_shows_it_and_never_one_it_does_not_show()
    {
        var first = Entry(1, 1, recognized: "右に敵", translated: null);
        var withText = Entry(1, 2, recognized: "右に敵", translated: "Two enemies on the right");

        var page = Run(Deliver(first), Deliver(withText), Deliver(first), Deliver(withText));

        var acknowledgments = Acknowledgments(page);
        Assert.Equal([(1, 1), (1, 2), (1, 2)], acknowledgments.Select(posted => posted.Entry));
        Assert.All(
            acknowledgments.Where(posted => posted.Entry == (1, 2)),
            posted => Assert.Contains("Two enemies on the right", posted.Shown, StringComparison.Ordinal));
        Assert.Equal("Two enemies on the right", page.TextOf("entry-1-translated"));
    }

    [Theory]
    [InlineData("nav-audio-devices", false)]
    [InlineData("nav-engines", false)]
    [InlineData("nav-audio-devices", true)]
    [InlineData("nav-engines", true)]
    [InlineData("nav-outgoing", false)]
    [InlineData("nav-outgoing", true)]
    [InlineData("nav-general", false)]
    [InlineData("nav-general", true)]
    public void A_translation_above_newer_captures_is_in_view_when_acknowledged_on_settings(string openView, bool withNotices)
    {
        var capturingOnOutgoing = withNotices && openView == "nav-outgoing";
        var translated = withNotices && !capturingOnOutgoing ? "Gather at the door now."
            : "Gather at the north entrance when the doors open. Leave the equipment in the truck and tell the night crew we will be back after lunch.";
        if (capturingOnOutgoing)
        {
            translated += " Ask them to keep the hallway clear and call us if the delivery arrives early.";
        }
        // A rejected key leaves its verdict in the Gemini card; an accepted one would confirm only in a toast.
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged)),
        });
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        if (withNotices)
        {
            Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
            rig.PageSays(AppRig.EnterGeminiKey(40, "synthetic-key-only-for-tests"));
            rig.PageSays("""
                {"type":"intent","id":41,"name":"create-profile","arguments":{
                    "name":"Second profile","userLanguage":"ja","callLanguage":"en","context":""}}
                """);
        }

        rig.Tap(KeyboardKey.F9);
        var openedAt = rig.Sent.Count;
        rig.Hold();
        rig.Steps.EndRecognize("ドアに集まって");
        for (var capture = 0; capture < 4; capture++)
        {
            rig.Hold();
        }
        if (capturingOnOutgoing)
        {
            rig.Keyboard.Down(KeyboardKey.F8);
            rig.Advance(TimeSpan.FromMilliseconds(100));
        }

        rig.Steps.EndTranslate(translated);
        rig.Steps.EndSynthesize();
        rig.Advance(Second);
        Assert.Empty(rig.ClipFrames());

        PageStep[] revealKey = openView == "nav-engines" && withNotices ? [Click("gemini-engine-row"), Reveal("gemini-key-feedback")] : [];
        var page = RunAtSize(800, 560, [.. rig.Sent.Take(openedAt).Select(Deliver), Click(openView), .. rig.Sent.Skip(openedAt).Select(Deliver), .. revealKey]);
        Assert.Equal(capturingOnOutgoing ? [1, 2, 3, 4, 5, 6] : [1, 2, 3, 4, 5], page.RowNumbers());
        if (withNotices)
        {
            Assert.True(page.IsShown("outgoing-now"));
            Assert.Contains("your own voice", page.TextOf("outgoing-now"), StringComparison.Ordinal);
            Assert.Equal(openView == "nav-engines", page.IsShown("gemini-key-feedback"));
            // "confirmations as short-lived toasts that push nothing": the profile's confirmation is a toast, clear of the line.
            Assert.True(page.IsHidden("save-feedback"));
            Assert.Contains("Profile created.", ToastsShown(page));
        }

        Assert.Equal(translated, page.TextOf("entry-1-translated"));
        var acknowledged = page.AcknowledgmentIndex(1, (int)rig.Entry(1)["revision"]!);
        Assert.True(page.TranslationVisibleWhenPosted[acknowledged], "The acknowledged translation is clipped.");

        rig.PageSays(page.Posted[acknowledged]);
        rig.Advance(Second);
        Assert.NotEmpty(rig.ClipFrames());
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
    }

    [Fact]
    public void Revisions_and_entries_sent_again_leave_one_row_per_number_in_order_showing_the_latest()
    {
        var page = Run(
            Deliver(Entry(2, 1, "二つ目", null)),
            Deliver(Entry(1, 1, "一つ目", null)),
            Deliver(Entry(1, 2, "一つ目", "The first")),
            Deliver(Entry(2, 1, "二つ目", null)),
            Deliver(Entry(1, 2, "一つ目", "The first")));

        Assert.Equal([1, 2], page.RowNumbers());
        Assert.Equal("The first", page.TextOf("entry-1-translated"));
        Assert.False(page.Has("entry-2-translated"));
    }

    [Fact]
    public void Each_outcome_is_told_apart_the_delay_appears_once_voicing_starts_and_a_failure_shows_its_cause()
    {
        using var rig = Translating();

        // Voiced: before its clip starts no delay is sent; once it starts the delay is.
        rig.Hold();
        rig.Steps.EndRecognize("一つ目");
        rig.Steps.EndTranslate("The first");
        var beforeVoicing = Run([.. rig.Sent.Select(Deliver)]);
        Assert.False(beforeVoicing.Has("entry-1-delay"));
        Assert.Equal("Waiting to be voiced", beforeVoicing.TextOf("entry-1-outcome"));
        rig.Steps.EndSynthesize();
        rig.Advance(Second);

        // Failed, with the engine's sentence.
        rig.Hold();
        rig.Steps.EndRecognize("二つ目");
        rig.Steps.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, "Gemini could not be reached.");

        var page = Run([.. rig.Sent.Select(Deliver)]);
        Assert.Equal("Voiced", page.TextOf("entry-1-outcome"));
        Assert.Matches(@"^\d+\.\d s delay$", page.TextOf("entry-1-delay"));
        Assert.Equal("Failed", page.TextOf("entry-2-outcome"));
        Assert.Equal("Gemini could not be reached.", page.TextOf("entry-2-cause"));
        Assert.Equal("Provider unreachable", page.TextOf("entry-2-cause-name"));
        Assert.False(page.Has("entry-2-delay"));
    }

    [Fact]
    public void The_cancel_control_stops_the_voice_drops_what_waits_and_the_next_hold_is_voiced()
    {
        using var rig = Translating();
        // Translating with nothing in flight, a cancel could do nothing, so its control is not offered (G12).
        Assert.True(Run([.. rig.Sent.Select(Deliver)]).IsDisabled("cancel"));

        // One utterance being voiced (a 2 s clip, started), another waiting behind it.
        rig.Hold();
        rig.Steps.EndRecognize("一つ目");
        rig.Steps.EndTranslate("The first");
        rig.Steps.EndSynthesize(ScriptedSteps.ShortClip with { Samples = Signals.Constant(0.25f, 2 * Second, 24_000) });
        rig.Hold();
        rig.Steps.EndRecognize("二つ目");
        rig.Steps.EndTranslate("The second");
        rig.Steps.EndSynthesize();
        rig.Advance(0.2 * Second);
        Assert.NotNull(rig.Entry(1)["delayMilliseconds"]);

        Assert.False(Run([.. rig.Sent.Select(Deliver)]).IsDisabled("cancel"));
        var clicked = Run([.. rig.Sent.Select(Deliver), Click("cancel")]);
        var cancel = Assert.Single(clicked.Posted, message => message.Contains("\"intent\"", StringComparison.Ordinal));
        Assert.Equal("cancel", (string)JsonNode.Parse(cancel)!["name"]!);
        rig.PageSays(cancel);
        rig.Advance(0.2 * Second);
        var framesAfterCancel = rig.ClipFrames().Count;
        rig.Advance(Second);

        Assert.Equal(framesAfterCancel, rig.ClipFrames().Count);
        Assert.InRange(framesAfterCancel, 1, (int)(1.0 * CableRate));
        Assert.Equal("translating", rig.Mode);
        var page = Run([.. rig.Sent.Select(Deliver)]);
        Assert.Equal("Cut short", page.TextOf("entry-1-outcome"));
        Assert.Equal("Not voiced", page.TextOf("entry-2-outcome"));

        rig.Hold();
        rig.Steps.EndRecognize("三つ目");
        rig.Steps.EndTranslate("The third");
        rig.Steps.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal("voiced", (string?)rig.Entry(3)["outcome"]);
        Assert.True(rig.ClipFrames().Count > framesAfterCancel);

        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0).IsSaved);
        rig.Tap(KeyboardKey.F9);
        Assert.True(Run([.. rig.Sent.Select(Deliver)]).IsDisabled("cancel"));
    }

    // Translating, with the page loaded and every entry acknowledged as the host sends it.
    private static AppRig Translating()
    {
        var rig = new AppRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        return rig;
    }

    private static string Entry(int number, int revision, string? recognized, string? translated) =>
        WindowMessages.Entry(new TranscriptEntry(number, revision, Direction.Outgoing, recognized, translated, null, null));

    private static List<((int Number, int Revision) Entry, string Shown)> Acknowledgments(PageRun page) =>
        page.Posted
            .Select((text, at) => (Message: JsonNode.Parse(text)!, Shown: page.ShownWhenPosted[at]))
            .Where(posted => (string)posted.Message["type"]! == "acknowledged")
            .Select(posted => (((int)posted.Message["number"]!, (int)posted.Message["revision"]!), posted.Shown))
            .ToList();
}
