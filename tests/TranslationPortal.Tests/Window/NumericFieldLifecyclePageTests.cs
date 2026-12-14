using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Number fields on Outgoing and Incoming show the saved value once left, revert invalid drafts on Tab or view switch
/// while keeping the error while focused, step length fields by their button step on ArrowUp/ArrowDown while keeping
/// millisecond input valid, never auto-save on a 400 ms timer, settle once on Enter, Tab or an in-page leave (rail,
/// lead, dialog), roll back on write failure, and discard unfinished drafts when the window hides or closes (G23).
/// </summary>
public sealed class NumericFieldLifecyclePageTests
{
    private sealed record FieldCase(
        string NavId,
        string InputId,
        string? SliderId,
        string Intent,
        string SavedText,
        string ValidTyped,
        string ValidWire,
        bool AcceptsZero);

    private static readonly FieldCase[] AllEightFields =
    [
        new("nav-outgoing", "open-mic-pause", null, "set-open-mic-pause", "0.8", "1.5", "1500", false),
        new("nav-outgoing", "open-mic-maximum", null, "set-open-mic-maximum", "15", "18", "18000", false),
        new("nav-outgoing", "outgoing-voice-volume", "slider-outgoing-voice-volume", "set-outgoing-voice-volume", "100", "45", "0.45", false),
        new("nav-outgoing", "outgoing-original-volume", "slider-outgoing-original-volume", "set-outgoing-original-volume", "30", "45", "0.45", true),
        new("nav-outgoing", "monitor-volume", "slider-monitor-volume", "set-monitor-volume", "30", "45", "0.45", true),
        new("nav-incoming", "incoming-pause", null, "set-incoming-pause", "0.8", "1.5", "1500", false),
        new("nav-incoming", "incoming-maximum", null, "set-incoming-maximum", "15", "18", "18000", false),
        new("nav-incoming", "incoming-voice-volume", "slider-incoming-voice-volume", "set-incoming-voice-volume", "100", "45", "0.45", false),
    ];

    private static void ReplaceFieldText(PointerSession page, string inputId, string text)
    {
        page.ClickId(inputId);
        page.Key("a", 65, control: true);
        page.Key("Backspace", 8);
        if (text.Length > 0)
        {
            page.TypeText(text);
        }
    }

    private static void DeliverNew(AppRig app, PointerSession page, int fromIndex)
    {
        foreach (var message in app.Sent.Skip(fromIndex))
        {
            page.Deliver(message);
        }
    }

    [Fact]
    public void Every_number_field_reverts_invalid_values_on_Tab_and_view_switch_and_saves_valid_ones_once()
    {
        foreach (var field in AllEightFields)
        {
            using var app = new AppRig();
            Assert.True(app.Settings.SetOutgoingOriginalVolume(0.3).IsSaved);
            Assert.True(app.Settings.SetMonitorVolume(0.3).IsSaved);
            app.PageLoaded();

            OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), InstallPageTimers()], "", page =>
            {
                page.ClickId(field.NavId);
                string[] refused = field.AcceptsZero ? ["999", ""] : ["999", "", "0"];

                // Refused values show their reason while focused and revert cleanly on Tab and on view switch.
                foreach (var bad in refused)
                {
                    foreach (var leaveByTab in new[] { true, false })
                    {
                        ReplaceFieldText(page, field.InputId, bad);
                        Assert.False(page.Evaluate<bool>($"document.getElementById('{field.InputId}-error').hidden"),
                            $"{field.InputId} should show an error for '{bad}' while focused.");
                        Assert.Equal("true", page.Evaluate<string>($"document.getElementById('{field.InputId}').getAttribute('aria-invalid')"));

                        if (leaveByTab)
                        {
                            page.Key("Tab", 9);
                        }
                        else
                        {
                            page.ClickId("nav-session");
                            page.ClickId(field.NavId);
                        }

                        Assert.Equal(field.SavedText, page.Evaluate<string>($"document.getElementById('{field.InputId}').value"));
                        Assert.True(page.Evaluate<bool>($"document.getElementById('{field.InputId}-error').hidden"),
                            $"{field.InputId} left an error after leaving '{bad}'.");
                        Assert.Null(page.Evaluate<string?>($"document.getElementById('{field.InputId}').getAttribute('aria-invalid')"));
                        if (field.SliderId is not null)
                        {
                            Assert.Equal(field.SavedText, page.Evaluate<string>($"document.getElementById('{field.SliderId}').value"));
                        }

                        Assert.Empty(page.Intents());
                    }
                }

                // The two fields whose minimum is 0 accept 0 and save it once on Tab.
                var expectedIntents = 0;
                if (field.AcceptsZero)
                {
                    ReplaceFieldText(page, field.InputId, "0");
                    Assert.True(page.Evaluate<bool>($"document.getElementById('{field.InputId}-error').hidden"));
                    page.Key("Tab", 9);
                    expectedIntents++;
                    var zeroIntents = page.Intents();
                    Assert.Equal(expectedIntents, zeroIntents.Length);
                    var sentBefore = app.Sent.Count;
                    app.PageSays(zeroIntents[^1]);
                    app.Settle();
                    DeliverNew(app, page, sentBefore);
                    Assert.Equal("0", page.Evaluate<string>($"document.getElementById('{field.InputId}').value"));
                }

                // A valid value left by Tab saves once and confirms as saved.
                ReplaceFieldText(page, field.InputId, field.ValidTyped);
                page.Key("Tab", 9);
                expectedIntents++;
                var intents = page.Intents();
                Assert.Equal(expectedIntents, intents.Length);
                var parsed = JsonNode.Parse(intents[^1])!;
                Assert.Equal(field.Intent, (string?)parsed["name"]);
                Assert.Equal(field.ValidWire, (string?)parsed["arguments"]!["value"]);
                var before = app.Sent.Count;
                app.PageSays(intents[^1]);
                app.Settle();
                DeliverNew(app, page, before);
                Assert.Equal(field.ValidTyped, page.Evaluate<string>($"document.getElementById('{field.InputId}').value"));
                Assert.Contains(SaveFeedback.ChangeSaved, page.Evaluate<string>("document.getElementById('toasts').textContent"), StringComparison.Ordinal);
                return true;
            });
        }
    }

    [Theory]
    [InlineData("enter")]
    [InlineData("tab")]
    [InlineData("rail")]
    [InlineData("lead")]
    [InlineData("dialog")]
    public void Typing_1_point_5_never_saves_at_1_and_settles_once_on_each_in_page_leave(string route)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        var sentBefore = app.Sent.Count;
        // Raise a setback banner so a lead ("Open Audio") is available when testing the lead route.
        if (route == "lead")
        {
            Assert.False((bool)app.PageAsksIncoming("on", id: 20)["accepted"]!);
            app.Settle();
        }

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), InstallPageTimers()], "", page =>
        {
            page.ClickId("nav-outgoing");
            ReplaceFieldText(page, "open-mic-pause", "1");
            page.Evaluate<bool>("(window.standInAdvanceTimers(1000), true)");
            Assert.Empty(page.Intents());

            page.TypeText(".5");
            page.Evaluate<bool>("(window.standInAdvanceTimers(1000), true)");
            Assert.Empty(page.Intents());

            switch (route)
            {
                case "enter":
                    page.KeyWithText("Enter", 13, "\r");
                    page.Key("Tab", 9);
                    break;
                case "tab":
                    page.Key("Tab", 9);
                    break;
                case "rail":
                    // Leave via view switch; settle synchronously before any deferred blur when the panel hides.
                    Assert.Equal(1, page.Evaluate<int>("""
                        (() => {
                          document.getElementById('nav-session').click();
                          return window.standInPosted.filter((m) => JSON.parse(m).type === 'intent').length;
                        })()
                        """));
                    break;
                case "lead":
                    // Leave via setback banner's fixing lead; settle synchronously before any deferred blur.
                    Assert.Equal(1, page.Evaluate<int>("""
                        (() => {
                          document.querySelector('#incoming-refusal button[data-fix-lack]').click();
                          return window.standInPosted.filter((m) => JSON.parse(m).type === 'intent').length;
                        })()
                        """));
                    break;
                case "dialog":
                    // Open Profile editor over Outgoing and settle synchronously without sending a duplicate on blur.
                    Assert.Equal(1, page.Evaluate<int>("""
                        (() => {
                          document.getElementById('profile-chip').click();
                          document.getElementById('profile-menu-edit').click();
                          if (document.getElementById('profile-editor').hidden) return -1;
                          return window.standInPosted.filter((m) => JSON.parse(m).type === 'intent').length;
                        })()
                        """));
                    break;
            }

            var request = Assert.Single(page.Intents());
            var json = JsonNode.Parse(request)!;
            Assert.Equal("set-open-mic-pause", (string?)json["name"]);
            Assert.Equal("1500", (string?)json["arguments"]!["value"]);

            // Triggering blur afterwards must not send a second save.
            page.Evaluate<bool>("(document.getElementById('open-mic-pause').blur(), true)");
            Assert.Single(page.Intents());

            // With storage failure, the field returns to the value in force and says the change was not saved.
            var before = app.Sent.Count;
            using (app.DenyCreatingSettingsFiles())
            {
                app.PageSays(request);
            }

            app.Settle();
            DeliverNew(app, page, before);
            Assert.Equal("0.8", page.Evaluate<string>("document.getElementById('open-mic-pause').value"));
            Assert.False(page.Evaluate<bool>("document.getElementById('save-feedback').hidden"));
            Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.OrdinalIgnoreCase);
            return true;
        });
    }

    [Fact]
    public void Window_hide_or_close_does_not_save_an_unfinished_draft_and_shows_the_saved_value_again()
    {
        using var app = new AppRig();
        app.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), InstallPageTimers()], "", page =>
        {
            page.ClickId("nav-outgoing");
            ReplaceFieldText(page, "open-mic-pause", "1.5");
            page.Evaluate<bool>("(window.standInAdvanceTimers(1000), true)");
            Assert.Empty(page.Intents());

            // Hiding the window (document.hidden becomes true) discards the draft without saving.
            page.Evaluate<bool>("""
                (() => {
                  Object.defineProperty(document, 'hidden', { configurable: true, get: () => true });
                  document.dispatchEvent(new Event('visibilitychange'));
                  Object.defineProperty(document, 'hidden', { configurable: true, get: () => false });
                  document.dispatchEvent(new Event('visibilitychange'));
                  return true;
                })()
                """);
            Assert.Empty(page.Intents());
            Assert.Equal("0.8", page.Evaluate<string>("document.getElementById('open-mic-pause').value"));

            // Closing the window while a direction runs (quit question opens) also does not save an unfinished draft.
            ReplaceFieldText(page, "open-mic-pause", "2.5");
            page.Deliver("""{"type":"quit-question","request":1,"outgoing":"translating","incomingOn":false,"dismissed":false}""");
            page.Key("Escape", 27);
            var intents = page.Intents();
            Assert.DoesNotContain(intents, text => (string?)JsonNode.Parse(text)?["name"] == "set-open-mic-pause");
            Assert.Equal("0.8", page.Evaluate<string>("document.getElementById('open-mic-pause').value"));
            return true;
        });
    }

    [Theory]
    [InlineData("nav-outgoing", "open-mic-pause", "set-open-mic-pause", "0.8", "0.9", "0.85", "0.9", "0.8", "0.15", "0.1", "4.95", "5", "0.855", "0.1", "1.2", "1200")]
    [InlineData("nav-outgoing", "open-mic-maximum", "set-open-mic-maximum", "15", "16", "15.25", "16", "15", "1.25", "1", "59.25", "60", "15.125", "1", "17", "17000")]
    [InlineData("nav-incoming", "incoming-pause", "set-incoming-pause", "0.8", "0.9", "0.85", "0.9", "0.8", "0.15", "0.1", "4.95", "5", "0.855", "0.1", "1.2", "1200")]
    [InlineData("nav-incoming", "incoming-maximum", "set-incoming-maximum", "15", "16", "15.25", "16", "15", "1.25", "1", "59.25", "60", "15.125", "1", "17", "17000")]
    public void Arrow_keys_snap_length_fields_to_the_button_step_clamp_at_bounds_and_refuse_finer_values(
        string navId, string fieldId, string intent, string initial, string steppedUp,
        string between, string betweenUp, string betweenDown, string nearMin, string min, string nearMax, string max,
        string offGridTyped, string increment, string gridTyped, string gridWire)
    {
        using var app = new AppRig();
        app.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId(navId);
            page.ClickId(fieldId);
            Assert.Equal(initial, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));

            // ArrowUp / ArrowDown step by the +/- buttons' step, not 1 ms.
            page.Key("ArrowUp", 38);
            Assert.Equal(steppedUp, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));
            page.Key("ArrowDown", 40);
            Assert.Equal(initial, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));

            // From a typed value between steps, ArrowUp/Down move to the neighbouring step, never to another value between.
            ReplaceFieldText(page, fieldId, between);
            page.Key("ArrowUp", 38);
            Assert.Equal(betweenUp, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));
            ReplaceFieldText(page, fieldId, between);
            page.Key("ArrowDown", 40);
            Assert.Equal(betweenDown, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));
            Assert.True(page.Evaluate<bool>($"document.getElementById('{fieldId}-error').hidden"));

            // At lower and upper bounds, arrows clamp and never leave an out-of-range value.
            ReplaceFieldText(page, fieldId, nearMin);
            page.Key("ArrowDown", 40);
            Assert.Equal(min, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));
            page.Key("ArrowDown", 40);
            Assert.Equal(min, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));
            Assert.True(page.Evaluate<bool>($"document.getElementById('{fieldId}-error').hidden"));

            ReplaceFieldText(page, fieldId, nearMax);
            page.Key("ArrowUp", 38);
            Assert.Equal(max, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));
            page.Key("ArrowUp", 38);
            Assert.Equal(max, page.Evaluate<string>($"document.getElementById('{fieldId}').value"));
            Assert.True(page.Evaluate<bool>($"document.getElementById('{fieldId}-error').hidden"));

            // A value finer than the step says the step and is not saved; a value on the step is saved in milliseconds.
            ReplaceFieldText(page, fieldId, offGridTyped);
            Assert.False(page.Evaluate<bool>($"document.getElementById('{fieldId}-error').hidden"));
            Assert.Contains($"in increments of {increment} seconds", page.Evaluate<string>($"document.getElementById('{fieldId}-error').textContent"));
            page.KeyWithText("Enter", 13, "\r");
            Assert.Empty(page.Intents());
            ReplaceFieldText(page, fieldId, gridTyped);
            Assert.True(page.Evaluate<bool>($"document.getElementById('{fieldId}-error').hidden"));
            page.KeyWithText("Enter", 13, "\r");
            var request = Assert.Single(page.Intents());
            var json = JsonNode.Parse(request)!;
            Assert.Equal(intent, (string?)json["name"]);
            Assert.Equal(gridWire, (string?)json["arguments"]!["value"]);
            return true;
        });
    }
}
