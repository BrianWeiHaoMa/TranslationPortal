using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Copying the transcript, or one entry, to the clipboard as text (G18): each entry's text says what the entry shows,
/// its direction, texts as far as they exist, cause, outcome or progress, delay and test mark, and nothing else; a voiced
/// entry's translated text is exactly what was voiced. Through the page's files in headless Edge, the composed app
/// supplying the voiced entry.
/// </summary>
public sealed class TranscriptCopyPageTests
{
    private static readonly StepFailure Unreachable = new(FailureCause.ProviderUnreachable, "Gemini could not be reached.");

    // One entry of each kind the transcript shows, as the host sends it, with the text its copy must be.
    private static readonly (TranscriptEntry Entry, string Text)[] Kinds =
    [
        (new(1, 3, Direction.Outgoing, "一つ目", "The first", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(1234)),
            "Outgoing\nRecognized: 一つ目\nTranslated: The first\nVoiced · 1.2 s delay"),
        (new(2, 3, Direction.Outgoing, "二つ目", "The second", UtteranceOutcome.CutShort, null, TimeSpan.FromMilliseconds(800)),
            "Outgoing\nRecognized: 二つ目\nTranslated: The second\nCut short · 0.8 s delay"),
        (new(3, 2, Direction.Outgoing, "三つ目", "The third", UtteranceOutcome.NotVoiced, null),
            "Outgoing\nRecognized: 三つ目\nTranslated: The third\nNot voiced"),
        (new(4, 2, Direction.Outgoing, "四つ目", null, UtteranceOutcome.Failed, Unreachable),
            "Outgoing\nRecognized: 四つ目\nProvider unreachable: Gemini could not be reached.\nFailed"),
        (new(5, 1, Direction.Outgoing, null, null, UtteranceOutcome.Failed, new StepFailure(FailureCause.NoSpeech, "No speech was heard.")),
            "Outgoing\nNo speech: No speech was heard.\nFailed"),
        (new(6, 1, Direction.Outgoing, null, null, null, null),
            "Outgoing\nRecognizing"),
        (new(7, 1, Direction.Outgoing, "七つ目", null, null, null),
            "Outgoing\nRecognized: 七つ目\nTranslating"),
        (new(8, 2, Direction.Outgoing, "八つ目", "The eighth", null, null),
            "Outgoing\nRecognized: 八つ目\nTranslated: The eighth\nWaiting to be voiced"),
        (new(9, 3, Direction.Outgoing, "九つ目", "The ninth", null, null, TimeSpan.FromMilliseconds(2050)),
            "Outgoing\nRecognized: 九つ目\nTranslated: The ninth\nVoicing · 2.0 s delay"),
        (new(10, 3, Direction.Outgoing, "テスト", "A test", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900), IsTest: true),
            "Outgoing · Test\nRecognized: テスト\nTranslated: A test\nVoiced · 0.9 s delay"),
    ];

    [Fact]
    public void Each_entry_copies_what_it_shows_and_nothing_else()
    {
        foreach (var (entry, text) in Kinds)
        {
            var page = Run(Deliver(WindowMessages.Entry(entry)), Click($"entry-{entry.Number}-copy"));

            Assert.Equal([text], page.Clipboard);
            Assert.Equal("Entry copied.", page.TextOf("copy-feedback"));
        }
    }

    [Fact]
    public void The_whole_copy_holds_every_entry_in_order_at_its_latest_revision()
    {
        var empty = Run();
        Assert.True(empty.IsDisabled("copy-transcript"));

        // Out of order, with an earlier revision of the first entry delivered before its latest.
        var first = Kinds[0].Entry;
        List<PageStep> steps = [Deliver(WindowMessages.Entry(first with { Revision = 1, TranslatedText = null, Outcome = null, Delay = null }))];
        steps.AddRange(Kinds.Skip(1).Reverse().Select(kind => Deliver(WindowMessages.Entry(kind.Entry))));
        steps.Add(Deliver(WindowMessages.Entry(first)));
        // An earlier revision arriving after the latest changes neither what is shown nor what is copied.
        steps.Add(Deliver(WindowMessages.Entry(first with { Revision = 2, Outcome = null, Delay = null })));
        steps.Add(Click("entry-1-copy"));
        steps.Add(Click("copy-transcript"));

        var page = Run([.. steps]);

        Assert.False(page.IsDisabled("copy-transcript"));
        Assert.Equal([Kinds[0].Text, string.Join("\n\n", Kinds.Select(kind => kind.Text))], page.Clipboard);
        Assert.Equal("Transcript copied.", page.TextOf("copy-feedback"));
    }

    [Fact]
    public void A_revision_arriving_while_its_copy_control_has_focus_keeps_the_focus_there()
    {
        var page = Run(
            Deliver(WindowMessages.Entry(Kinds[6].Entry)),
            PressKey("entry-7-copy", "Shift"),
            Deliver(WindowMessages.Entry(Kinds[7].Entry with { Number = 7 })));

        Assert.Equal("entry-7-copy", page.FocusedId);
        Assert.Equal("Waiting to be voiced", page.TextOf("entry-7-outcome"));
    }

    [Fact]
    public void A_voiced_entrys_copied_translation_is_exactly_the_string_given_to_synthesize()
    {
        const string recognized = "  右に敵が二人いる、気をつけて 🎯 ";
        const string translated = " <b>5 < 6 & \"7\"</b>\n二人  😀 ";
        using var rig = new AppRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);

        rig.Hold();
        rig.Steps.EndRecognize(recognized);
        rig.Steps.EndTranslate(translated);
        var synthesized = rig.Steps.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
        var page = Run([.. rig.Sent.Select(Deliver), Click("entry-1-copy"), Click("copy-transcript")]);

        Assert.Equal(2, page.Clipboard.Count);
        Assert.All(page.Clipboard, copied => Assert.Equal(page.Clipboard[0], copied));
        var lines = page.Clipboard[0];
        var delay = (long)rig.Entry(1)["delayMilliseconds"]! / 1000.0;
        Assert.Equal(
            $"Outgoing\nRecognized: {recognized}\nTranslated: {synthesized.Text}\nVoiced · {delay.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s delay",
            lines);
    }

    [Fact]
    public void A_refused_clipboard_says_nothing_was_copied()
    {
        var page = Run(Deliver(WindowMessages.Entry(Kinds[0].Entry)), RefuseClipboard(), Click("entry-1-copy"));

        Assert.Empty(page.Clipboard);
        Assert.Contains("Nothing was copied", page.TextOf("copy-feedback"), StringComparison.Ordinal);
        Assert.Contains("class=\"copy-feedback is-error\" id=\"copy-feedback\"", page.Dom, StringComparison.Ordinal);
    }
}
