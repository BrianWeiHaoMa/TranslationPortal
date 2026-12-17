using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OperatedPageSession;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Decimal-comma handling across all eight Outgoing and Incoming numeric settings fields operated with real browser
/// key-by-key typing, text insertion, Enter, Tab/blur, ArrowUp/ArrowDown, stepper buttons, sliders, and IME composition
/// (F3, G7, G9, G10, G13, G23, G26, G28): unambiguous decimal commas save exact fractions and persist across restart,
/// whole-second maximum-length fields reject fractional drafts, and ambiguous thousands-style comma groupings or
/// malformed separators are visibly rejected without posting a save.
/// </summary>
public sealed class DecimalCommaSettingsPageTests
{
    private sealed record FractionalCase(
        string NavId,
        string InputId,
        string Intent,
        string Draft,
        string Wire,
        string Display,
        bool KeyByKey,
        bool Enter);

    private static readonly FractionalCase[] FractionalCases =
    [
        new("nav-outgoing", "open-mic-pause", "set-open-mic-pause", "0,4", "400", "0.4", true, true),
        new("nav-outgoing", "outgoing-original-volume", "set-outgoing-original-volume", "7,5", "0.075", "7.5", true, true),
        new("nav-outgoing", "outgoing-voice-volume", "set-outgoing-voice-volume", "2,5", "0.025", "2.5", false, false),
        new("nav-outgoing", "monitor-volume", "set-monitor-volume", "3,5", "0.035", "3.5", true, false),
        new("nav-incoming", "incoming-pause", "set-incoming-pause", "0,3", "300", "0.3", false, true),
        new("nav-incoming", "incoming-voice-volume", "set-incoming-voice-volume", "5,5", "0.055", "5.5", true, false),
        new("nav-incoming", "incoming-voice-volume", "set-incoming-voice-volume", "4,2", "0.042", "4.2", false, true),
    ];

    [Fact]
    public void Fractional_fields_save_decimal_commas_from_key_by_key_typing_and_insertion_across_Enter_Tab_and_restart()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.MakeEverythingPresent();
            app.PageLoaded();
            Assert.True((bool)app.PageAsks("translating", id: 10)["accepted"]!);
            app.Settle();
            var sentCursor = app.Sent.Count;

            OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
            {
                var intentCursor = 0;
                foreach (var item in FractionalCases)
                {
                    CommitFractionalCase(app, page, item, ref intentCursor, ref sentCursor);
                }

                // Also confirm whole-string insertion on open-mic-pause and outgoing-original-volume posts exact fractions.
                page.ClickId("nav-outgoing");
                CommitFractionalCase(app, page, new("nav-outgoing", "open-mic-pause", "set-open-mic-pause", "0,6", "600", "0.6", false, false), ref intentCursor, ref sentCursor);
                CommitFractionalCase(app, page, new("nav-outgoing", "open-mic-pause", "set-open-mic-pause", "0,4", "400", "0.4", false, true), ref intentCursor, ref sentCursor);
                CommitFractionalCase(app, page, new("nav-outgoing", "outgoing-original-volume", "set-outgoing-original-volume", "7,5", "0.075", "7.5", false, false), ref intentCursor, ref sentCursor);
                return true;
            });

            AssertSavedFractionalValues(app);
        }

        using var restarted = new AppRig(storage: storage);
        restarted.PageLoaded();
        AssertSavedFractionalValues(restarted);
        OperateAtCssViewport(1280, 800, [.. restarted.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            Assert.Equal(["0.4", "7.5", "2.5", "3.5"], new[] { "open-mic-pause", "outgoing-original-volume", "outgoing-voice-volume", "monitor-volume" }.Select(id => Value(page, id)));
            page.ClickId("nav-incoming");
            Assert.Equal(["0.3", "4.2"], new[] { "incoming-pause", "incoming-voice-volume" }.Select(id => Value(page, id)));
            return true;
        });
    }

    [Fact]
    public void Stepping_from_decimal_comma_drafts_uses_the_parsed_value_for_arrows_and_stepper_buttons()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var sentCursor = app.Sent.Count;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var intentCursor = 0;
            page.ClickId("nav-outgoing");

            ReplaceField(page, "open-mic-pause", "0,4", keyByKey: true);
            page.Key("ArrowUp", 0x26);
            Assert.Equal("0.5", Value(page, "open-mic-pause"));
            page.Key("ArrowDown", 0x28);
            Assert.Equal("0.4", Value(page, "open-mic-pause"));
            Assert.Equal(intentCursor, page.Intents().Length);
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-pause", "400");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            page.Key("Tab", 0x09);

            // Adjacent grid snapping holds even for fine off-grid comma drafts (0,39999999 -> 0.4, 15,00000001 -> 15).
            ReplaceField(page, "open-mic-pause", "0,39999999", keyByKey: false);
            Assert.Equal("true", AriaInvalid(page, "open-mic-pause"));
            page.Key("ArrowUp", 0x26);
            Assert.Equal("0.4", Value(page, "open-mic-pause"));
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-pause", "400");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            page.Key("Tab", 0x09);

            ReplaceField(page, "open-mic-maximum", "15,00000001", keyByKey: false);
            Assert.Equal("true", AriaInvalid(page, "open-mic-maximum"));
            page.Key("ArrowDown", 0x28);
            Assert.Equal("15", Value(page, "open-mic-maximum"));
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-maximum", "15000");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            page.Key("Tab", 0x09);

            // Stepper + and − buttons step from active comma drafts (never 4.1 or 3.9).
            ReplaceField(page, "open-mic-pause", "0,4", keyByKey: true);
            ClickStep(page, "open-mic-pause", 1);
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-pause", "500");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal("0.5", Value(page, "open-mic-pause"));

            ReplaceField(page, "open-mic-pause", "0,4", keyByKey: false);
            ClickStep(page, "open-mic-pause", -1);
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-pause", "300");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal("0.3", Value(page, "open-mic-pause"));

            ReplaceField(page, "open-mic-pause", "0,1", keyByKey: true);
            Assert.True(StepDisabled(page, "open-mic-pause", -1));
            Assert.False(StepDisabled(page, "open-mic-pause", 1));
            page.Key("Tab", 0x09);
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-pause", "100");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);

            page.ClickId("nav-incoming");
            ReplaceField(page, "incoming-pause", "0,3", keyByKey: true);
            ClickStep(page, "incoming-pause", 1);
            AssertSingleNewIntent(page, intentCursor, "set-incoming-pause", "400");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal("0.4", Value(page, "incoming-pause"));

            ReplaceField(page, "incoming-pause", "0,3", keyByKey: false);
            page.Key("ArrowDown", 0x28);
            Assert.Equal("0.2", Value(page, "incoming-pause"));
            page.Key("Tab", 0x09);
            AssertSingleNewIntent(page, intentCursor, "set-incoming-pause", "200");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal(200, app.Settings.Current.IncomingPauseMilliseconds);
            return true;
        });
    }

    [Fact]
    public void Refused_save_of_a_decimal_comma_draft_recovers_cleanly_and_allows_retry()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 10)["accepted"]!);
        app.Settle();
        var sentCursor = app.Sent.Count;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var intentCursor = 0;
            page.ClickId("nav-outgoing");

            ReplaceField(page, "outgoing-original-volume", "7,5", keyByKey: true);
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertSingleNewIntent(page, intentCursor, "set-outgoing-original-volume", "0.075");
            using (app.DenyCreatingSettingsFiles())
            {
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            }

            Assert.Equal("0", Value(page, "outgoing-original-volume"));
            Assert.Equal("0", Value(page, "slider-outgoing-original-volume"));
            Assert.True(Hidden(page, "outgoing-original-state"));
            Assert.False(Hidden(page, "save-feedback"));

            ReplaceField(page, "outgoing-original-volume", "7,5", keyByKey: true);
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertSingleNewIntent(page, intentCursor, "set-outgoing-original-volume", "0.075");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            page.Key("Tab", 0x09);
            Assert.Equal("7.5", Value(page, "outgoing-original-volume"));
            Assert.True(Hidden(page, "save-feedback"));
            Assert.False(Hidden(page, "outgoing-original-state"));

            ReplaceField(page, "open-mic-pause", "0,4", keyByKey: false);
            page.Key("Tab", 0x09);
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-pause", "400");
            using (app.DenyCreatingSettingsFiles())
            {
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            }

            Assert.Equal("0.8", Value(page, "open-mic-pause"));
            Assert.False(Hidden(page, "save-feedback"));

            ReplaceField(page, "open-mic-pause", "0,4", keyByKey: true);
            page.Key("Tab", 0x09);
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-pause", "400");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal("0.4", Value(page, "open-mic-pause"));
            Assert.True(Hidden(page, "save-feedback"));
            return true;
        });

        Assert.Equal((0.075, 400), (app.Settings.Current.OutgoingOriginalVolume, app.Settings.Current.OpenMicPauseMilliseconds));
    }

    [Theory]
    [InlineData("nav-outgoing", "open-mic-maximum", "set-open-mic-maximum")]
    [InlineData("nav-incoming", "incoming-maximum", "set-incoming-maximum")]
    public void Whole_second_maximum_fields_reject_decimal_comma_fractions_without_concatenating_digits(
        string navId, string fieldId, string intent)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var sentCursor = app.Sent.Count;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var intentCursor = 0;
            page.ClickId(navId);

            foreach (var (draft, keyByKey) in new[] { ("1,5", true), ("2,5", false) })
            {
                AssertRejectedDraft(page, fieldId, draft, keyByKey, "15", intentCursor, "in increments of 1 seconds");
            }

            // Stepping from "1,5" snaps around 1.5 (to 2 or 1), never from concatenated 15 (16 or 14).
            ReplaceField(page, fieldId, "1,5", keyByKey: true);
            page.Key("ArrowUp", 0x26);
            Assert.Equal("2", Value(page, fieldId));
            ReplaceField(page, fieldId, "1,5", keyByKey: false);
            page.Key("ArrowDown", 0x28);
            Assert.Equal("1", Value(page, fieldId));
            Assert.Equal(intentCursor, page.Intents().Length);

            ReplaceField(page, fieldId, "1,5", keyByKey: true);
            ClickStep(page, fieldId, 1);
            AssertSingleNewIntent(page, intentCursor, intent, "2000");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal("2", Value(page, fieldId));
            return true;
        });

        Assert.Equal(2000, fieldId == "open-mic-maximum"
            ? app.Settings.Current.OpenMicMaximumMilliseconds
            : app.Settings.Current.IncomingMaximumMilliseconds);
    }

    [Fact]
    public void Ambiguous_off_step_and_malformed_drafts_are_rejected_across_microphone_gain_and_timing_fields()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var sentCursor = app.Sent.Count;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var intentCursor = 0;
            page.ClickId("nav-outgoing");

            foreach (var (bad, keyByKey) in new[]
            {
                ("1,000", true), ("1,000", false), ("0,400", true), ("1,2,3", true),
                ("1,2.3", false), ("1e", true), ("-1e-9", false),
            })
            {
                AssertRejectedDraft(page, "outgoing-original-volume", bad, keyByKey, "0", intentCursor, stepUpTest: true);
                Assert.True(Hidden(page, "outgoing-original-state"));
            }

            foreach (var (navId, pauseId, pauseIntent) in new[]
            {
                ("nav-outgoing", "open-mic-pause", "set-open-mic-pause"),
                ("nav-incoming", "incoming-pause", "set-incoming-pause"),
            })
            {
                page.ClickId(navId);
                AssertRejectedDraft(page, pauseId, "0,45", true, "0.8", intentCursor, "in increments of 0.1 seconds");
                foreach (var bad in new[] { "1,000", "0,400", "1,2,3", "1,2.3", "1e" })
                {
                    AssertRejectedDraft(page, pauseId, bad, bad == "1,000", "0.8", intentCursor);
                }

                // Stepping from an ambiguous "1,000" draft falls back to the saved 0.8 (never 1.1 or 5.0).
                ReplaceField(page, pauseId, "1,000", keyByKey: false);
                Assert.False(StepDisabled(page, pauseId, 1));
                ClickStep(page, pauseId, 1);
                AssertSingleNewIntent(page, intentCursor, pauseIntent, "900");
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
                Assert.Equal("0.9", Value(page, pauseId));
            }

            foreach (var (navId, fieldId) in new[] { ("nav-outgoing", "outgoing-voice-volume"), ("nav-incoming", "incoming-voice-volume") })
            {
                page.ClickId(navId);
                AssertRejectedDraft(page, fieldId, "0,0", true, "100", intentCursor);
                AssertRejectedDraft(page, fieldId, "0,5", true, "100", intentCursor);
            }

            return true;
        });
    }

    [Fact]
    public void Dot_decimals_range_sliders_and_IME_composition_keep_working()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var sentCursor = app.Sent.Count;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var intentCursor = 0;
            page.ClickId("nav-outgoing");

            ReplaceField(page, "open-mic-pause", "1.4", keyByKey: true);
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertSingleNewIntent(page, intentCursor, "set-open-mic-pause", "1400");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            page.Key("Tab", 0x09);
            Assert.Equal("1.4", Value(page, "open-mic-pause"));

            ClickSelector(page, "#slider-outgoing-original-volume");
            Assert.Equal(intentCursor + 1, page.Intents().Length);
            Assert.Equal("set-outgoing-original-volume", (string?)JsonNode.Parse(page.Intents()[intentCursor])!["name"]);
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.InRange(app.Settings.Current.OutgoingOriginalVolume, 0.45, 0.55);

            // IME composition does not commit while composing, then commits on Enter once text is inserted.
            ReplaceField(page, "outgoing-original-volume", "", keyByKey: false);
            page.Compose("7,5");
            page.Evaluate<bool>("""
                (document.getElementById('outgoing-original-volume').dispatchEvent(
                  new KeyboardEvent('keydown', { key: 'Enter', isComposing: true, bubbles: true, cancelable: true })), true)
                """);
            Assert.Equal(intentCursor, page.Intents().Length);
            page.TypeText("7,5");
            page.KeyWithText("Enter", 0x0D, "\r");
            AssertSingleNewIntent(page, intentCursor, "set-outgoing-original-volume", "0.075");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Equal(0.075, app.Settings.Current.OutgoingOriginalVolume);
            return true;
        });
    }

    private static void CommitFractionalCase(AppRig app, PointerSession page, FractionalCase item, ref int intentCursor, ref int sentCursor)
    {
        page.ClickId(item.NavId);
        ReplaceField(page, item.InputId, item.Draft, item.KeyByKey);
        Assert.Equal(item.Draft, Value(page, item.InputId));
        Assert.Null(AriaInvalid(page, item.InputId));
        Assert.True(Hidden(page, item.InputId + "-error"));
        if (item.InputId == "outgoing-original-volume" && app.Settings.Current.OutgoingOriginalVolume == 0)
        {
            Assert.True(Hidden(page, "outgoing-original-state"));
        }

        if (item.Enter)
        {
            page.KeyWithText("Enter", 0x0D, "\r");
        }
        else
        {
            page.Key("Tab", 0x09);
        }

        AssertSingleNewIntent(page, intentCursor, item.Intent, item.Wire);
        AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
        if (item.Enter)
        {
            Assert.Equal(item.InputId, page.Evaluate<string>("document.activeElement.id"));
            Assert.Equal(item.Draft, Value(page, item.InputId));
            page.Key("Tab", 0x09);
            Assert.Equal(intentCursor, page.Intents().Length);
        }

        Assert.Equal(item.Display, Value(page, item.InputId));
        if (item.InputId == "outgoing-original-volume")
        {
            Assert.False(Hidden(page, "outgoing-original-state"));
            Assert.Contains("Call also hears you", page.TextOf("outgoing-original-state"), StringComparison.Ordinal);
            Assert.Equal(item.Display, Value(page, "slider-outgoing-original-volume"));
        }
    }

    private static void AssertSavedFractionalValues(AppRig app)
    {
        Assert.Equal(400, app.Settings.Current.OpenMicPauseMilliseconds);
        Assert.Equal(300, app.Settings.Current.IncomingPauseMilliseconds);
        Assert.Equal(0.075, app.Settings.Current.OutgoingOriginalVolume);
        Assert.Equal(0.025, app.Settings.Current.OutgoingVoiceVolume);
        Assert.Equal(0.035, app.Settings.Current.MonitorVolume);
        Assert.Equal(0.042, app.Settings.Current.IncomingVoiceVolume);
    }

    private static void AssertRejectedDraft(
        PointerSession page, string fieldId, string draft, bool keyByKey, string savedDisplay,
        int expectedIntents, string? expectedHintFragment = null, bool stepUpTest = false)
    {
        ReplaceField(page, fieldId, draft, keyByKey);
        Assert.Equal(draft, Value(page, fieldId));
        Assert.Equal("true", AriaInvalid(page, fieldId));
        Assert.False(Hidden(page, fieldId + "-error"));
        if (expectedHintFragment is not null)
        {
            Assert.Contains(expectedHintFragment, page.TextOf(fieldId + "-error"), StringComparison.Ordinal);
        }

        page.KeyWithText("Enter", 0x0D, "\r");
        if (stepUpTest)
        {
            page.Key("ArrowUp", 0x26);
        }

        Assert.Equal(expectedIntents, page.Intents().Length);
        Assert.Equal("true", AriaInvalid(page, fieldId));

        page.Key("Tab", 0x09);
        Assert.Equal(expectedIntents, page.Intents().Length);
        Assert.Equal(savedDisplay, Value(page, fieldId));
        Assert.Null(AriaInvalid(page, fieldId));
        Assert.True(Hidden(page, fieldId + "-error"));
    }

    private static void ReplaceField(PointerSession page, string inputId, string text, bool keyByKey)
    {
        page.ClickId(inputId);
        page.Key("a", 0x41, control: true);
        page.Key("Backspace", 0x08);
        if (text.Length == 0)
        {
            return;
        }

        if (!keyByKey)
        {
            page.TypeText(text);
            return;
        }

        foreach (var ch in text)
        {
            var vk = ch switch
            {
                >= '0' and <= '9' => (int)ch,
                ',' => 0xBC,
                '.' => 0xBE,
                '-' => 0xBD,
                'e' => 0x45,
                _ => char.ToUpperInvariant(ch),
            };
            page.KeyWithText(ch.ToString(), vk, ch.ToString());
        }
    }

    private static void ClickStep(PointerSession page, string fieldId, int direction) =>
        ClickSelector(page, $"[data-step-target='{fieldId}'][data-step-dir='{direction}']");

    private static void AssertSingleNewIntent(PointerSession page, int intentCursor, string expectedName, string expectedValue)
    {
        var intents = page.Intents();
        Assert.Equal(intentCursor + 1, intents.Length);
        var posted = JsonNode.Parse(intents[intentCursor])!;
        Assert.Equal(expectedName, (string?)posted["name"]);
        Assert.Equal(expectedValue, (string?)posted["arguments"]!["value"]);
    }

    private static string Value(PointerSession page, string id) => page.Evaluate<string>($"document.getElementById('{id}').value");

    private static string? AriaInvalid(PointerSession page, string id) => page.Evaluate<string?>($"document.getElementById('{id}').getAttribute('aria-invalid')");

    private static bool Hidden(PointerSession page, string id) => page.Evaluate<bool>($"document.getElementById('{id}').hidden");

    private static bool StepDisabled(PointerSession page, string fieldId, int direction) =>
        page.Evaluate<bool>($"document.querySelector(\"[data-step-target='{fieldId}'][data-step-dir='{direction}']\").disabled");
}
