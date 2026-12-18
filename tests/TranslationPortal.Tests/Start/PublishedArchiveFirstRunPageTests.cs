using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// Holds the archive's README (its private test and first call steps, and Optional's Profiles note) directly against the live page
/// rendered in headless Edge, so every control the text names matches the visible label in the state the step describes.
/// </summary>
public sealed partial class PublishedArchiveTests
{
    private const string ReadmeCheckHelpers = """
        window.tpReadmeCheck = {
          shownText(selector) {
            const el = document.querySelector(selector);
            if (!el || el.closest('[hidden]') || el.getClientRects().length === 0 || getComputedStyle(el).visibility === 'hidden') return null;
            return (el.textContent || '').replace(/\s+/g, ' ').trim();
          },
          isHidden(selector) {
            const el = document.querySelector(selector);
            return !el || Boolean(el.closest('[hidden]')) || el.getClientRects().length === 0 || getComputedStyle(el).visibility === 'hidden';
          },
        };
        """;

    private static string NoGeminiKeyMessage() =>
        EngineMessages.CloudKey(EngineName.Gemini, new CloudKeyStatus(false, false, null), busy: false, feedback: null);

    [Fact]
    [Trait("Needs", "Browser")]
    public void The_first_call_section_names_every_control_as_the_page_shows_it_in_each_state()
    {
        var parts = FirstCallParts();
        var optional = Regex.Replace(Section("Optional"), @"\s+", " ");

        CheckFirstRunWithCable(parts);
        CheckFirstRunWithoutCable(parts);
        CheckReadyAndCallAppStates(parts, optional);

        // Local sends nothing off the PC (G2), Gemini sends speech/text/context/conversation to Google (G3),
        // and the test switch appears only once active or with entries.
        Assert.Contains("without sending your speech, the call's speech, recognized text or profile context off it", parts.Step1, StringComparison.Ordinal);
        Assert.Contains("Gemini sends your speech, the call app's speech while Incoming or Listening is on, recognized text, profile context and recent conversation to Google.", parts.Step1, StringComparison.Ordinal);
        Assert.Contains("Once a test is on, or once the transcript has entries while outgoing is Off, the Test in headphones switch at the top of the transcript appears", parts.Test, StringComparison.Ordinal);
    }

    private static void CheckFirstRunWithCable(FirstCallSections parts)
    {
        // The real local engine over an empty models folder, so the page gets both model sets as the app sends them.
        using var app = new AppRig(withCable: true, openLocalModels: LocalModels.Open, scriptedCloud: true);
        app.Local.SetReady(false);
        app.Gemini.SetReady(false);
        var mic = app.Edge.AddMicrophone("mic-1", "USB Microphone");
        var hp = app.Edge.AddHeadphones("hp-1", "USB Headphones");
        app.Edge.SetDefault(EndpointFlow.Capture, mic);
        app.Edge.SetDefault(EndpointFlow.Render, hp);
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(NoGeminiKeyMessage())], ReadmeCheckHelpers, page =>
        {
            AssertShownAndNamed(page, "#transcript-empty-title", parts.Intro);
            AssertShownAndNamed(page, "[data-setup-line='engine'] strong", parts.Intro);
            AssertShownAndNamed(page, "[data-setup-line='devices'] strong", parts.Intro);
            AssertShownAndNamed(page, "[data-setup-line='profile'] strong", parts.Intro);
            AssertShownAndNamed(page, "[data-setup-line='virtual-microphone'] strong", parts.Intro);
            AssertShownAndNamed(page, "#setup-engine", parts.Intro, parts.Step1);
            AssertShownAndNamed(page, "#use-gemini-from-setup", parts.Step1);
            AssertShownAndNamed(page, "#use-windows-default-devices", parts.Intro, parts.Step2);
            AssertShownAndNamed(page, "#setup-devices", parts.Step2);
            AssertShownAndNamed(page, "#setup-profile", parts.Step3);
            AssertShownAndNamed(page, "#setup-virtual-microphone", parts.CallApp);
            AssertShownAndNamed(page, "#start-headphone-test-label", parts.Test);
            Assert.True(page.Evaluate<bool>("document.getElementById('start-headphone-test').disabled"));
            Assert.StartsWith("Test needs:", page.TextOf("start-headphone-test-reason"));
            Assert.True(page.Evaluate<bool>("tpReadmeCheck.isHidden('#headphone-test-switch')"));
            Assert.True(page.Evaluate<bool>("tpReadmeCheck.isHidden('#start-call')"));

            page.ClickId("use-gemini-from-setup");
            AssertShownAndNamed(page, "#engine-group-local-title", parts.Step1);
            AssertShownAndNamed(page, "#local-engine-row .engine-row-name", parts.Step1);
            AssertShownAndNamed(page, "#engine-group-cloud-title", parts.Step1);
            AssertShownAndNamed(page, "#gemini-engine-row .engine-row-name", parts.Step1);
            AssertShownAndNamed(page, "#compare-engines", parts.Step1);
            AssertShownAndNamed(page, "#save-gemini-key", parts.Step1);
            page.ClickId("local-engine-row");
            AssertShownAndNamed(page, "#download-local-models-words", parts.Step1);

            page.ClickId("nav-audio-devices");
            AssertShownAndNamed(page, "#audio-this-pc-title", parts.Step2);
            AssertShownAndNamed(page, "#headphone-test", parts.Step2);
            AssertShownAndNamed(page, "#audio-call-app-title", parts.CallApp);
            AssertShownAndNamed(page, "#audio-virtual-mic-name", parts.CallApp);
            AssertShownAndNamed(page, "#copy-virtual-mic-name", parts.CallApp);
            AssertShownAndNamed(page, "#call-app-check-label", parts.CallApp);

            page.ClickId("nav-profiles");
            AssertShownAndNamed(page, "#create-first-profile", parts.Step3);
            page.ClickId("create-first-profile");
            AssertShownAndNamed(page, "label[for='profile-name']", parts.Step3);
            AssertShownAndNamed(page, "label[for='profile-user-language']", parts.Step3);
            AssertShownAndNamed(page, "label[for='profile-call-language']", parts.Step3);
            AssertShownAndNamed(page, "label[for='profile-context']", parts.Step3);
            AssertShownAndNamed(page, "#save-profile", parts.Step3);
            page.ClickId("cancel-profile-edit");

            var profileId = app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "").ProfileId!;
            Assert.True(app.Settings.SelectProfile(profileId).IsSaved);
            app.Settle();
            page.Deliver(app.View.ToJsonString());
            AssertShownAndNamed(page, "#setup-return-session", parts.Intro);
            Assert.StartsWith("Next:", page.TextOf("setup-return-next"));
            Assert.Contains("Next", parts.Intro, StringComparison.Ordinal);
            return true;
        });
    }

    private static void CheckFirstRunWithoutCable(FirstCallSections parts)
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], ReadmeCheckHelpers, page =>
        {
            AssertShownAndNamed(page, "#setup-virtual-microphone", parts.Intro, parts.CallApp);
            Assert.True(page.Evaluate<bool>("tpReadmeCheck.isHidden('#headphone-test-switch')"));

            page.ClickId("start-headphone-test");
            app.PageSays(Assert.Single(page.Intents(), i => (string?)JsonNode.Parse(i)!["name"] == "start-headphone-test"));
            app.WaitForView(v => (bool?)v["headphoneTest"]!["awaitingHold"] == true);
            page.Deliver(app.View.ToJsonString());
            AssertShownAndNamed(page, "#headphone-test-switch .test-switch-long", parts.Test);

            app.Hold();
            app.Steps.EndRecognize("こんにちは");
            app.Steps.EndTranslate("Hello");
            app.Steps.EndSynthesize();
            app.Settle();
            page.Deliver(app.Entry(1).ToJsonString());
            app.PageSays(page.Evaluate<string[]>("window.standInPosted").Last(m => (string?)JsonNode.Parse(m)!["type"] == "acknowledged"));
            app.Advance(TimeSpan.FromMilliseconds(500));
            page.Deliver(app.Entry(1).ToJsonString());
            Assert.True(page.Evaluate<bool>("tpReadmeCheck.isHidden('#session-entries-bar')"));

            page.ClickId("headphone-test-switch");
            app.PageSays(Assert.Single(page.Intents(), i => (string?)JsonNode.Parse(i)!["name"] == "stop-headphone-test"));
            app.Settle();
            page.Deliver(app.View.ToJsonString());

            AssertShownAndNamed(page, "#session-entries-setup-heading", parts.Intro);
            AssertShownAndNamed(page, "#setup-virtual-microphone", parts.CallApp);
            AssertShownAndNamed(page, "#headphone-test-switch .test-switch-long", parts.Test);
            return true;
        });
    }

    private static void CheckReadyAndCallAppStates(FirstCallSections parts, string optional)
    {
        using var app = new AppRig(withCable: true);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        Assert.True(app.Settings.CreateProfile("Second", Language.English, Language.Japanese, "").IsSaved);
        app.PageLoaded();
        app.Settle();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], ReadmeCheckHelpers, page =>
        {
            Assert.Equal("Start translating", AssertShownAndNamed(page, "#start-call-label", parts.Step6));
            AssertShownAndNamed(page, "#start-headphone-test-label", parts.Test);
            AssertShownAndNamed(page, "#outgoing-off", parts.CallApp);
            AssertShownAndNamed(page, "#outgoing-translating", parts.Step6);
            Assert.True(page.Evaluate<bool>("tpReadmeCheck.isHidden('#headphone-test-switch')"));

            page.ClickId("nav-engines");
            page.ClickId("gemini-engine-row");
            AssertShownAndNamed(page, "#select-gemini", parts.Step1);

            page.ClickId("nav-profiles");
            AssertShownAndNamed(page, "#active-profiles-title", optional);
            AssertShownAndNamed(page, "#separate-profile-label", optional);
            page.ClickId("separate-incoming-toggle");
            page.ClickId("profile-more-1");
            AssertShownAndNamed(page, "#select-profile-1", optional);
            AssertShownAndNamed(page, "#select-incoming-profile-1", optional);
            page.ClickId("profile-more-1");

            var callApp = new CallAppChoice(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord");
            app.Edge.AddProcess(200, 0, 300, callApp.Path, callApp.ProductName, callApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
            Assert.True(app.Settings.ChooseCallApp(callApp).IsSaved);
            app.Settle();
            page.ClickId("nav-session");
            page.Deliver(app.View.ToJsonString());
            Assert.Equal("Start call · Translating + Incoming", AssertShownAndNamed(page, "#start-call-label", parts.Step6));
            return true;
        });
    }

    private static string AssertShownAndNamed(PointerSession page, string selector, params string[] sections)
    {
        var text = page.Evaluate<string?>($"tpReadmeCheck.shownText({JsonSerializer.Serialize(selector)})");
        Assert.False(string.IsNullOrEmpty(text), $"Expected \"{selector}\" to be visible with text on the page.");
        foreach (var section in sections)
        {
            Assert.Contains(text!, section, StringComparison.Ordinal);
        }

        return text!;
    }

    private static FirstCallSections FirstCallParts()
    {
        var firstCall = Regex.Replace(Section("Try it in your headphones first") + Section("To make your first call"), @"\s+", " ");

        // Strip each step's heading so a step's heading never masks a missing or wrong control label in its body.
        string BodyAfter(string heading, string? nextHeading)
        {
            var from = firstCall.IndexOf(heading, StringComparison.Ordinal);
            Assert.True(from >= 0, $"Missing \"{heading}\" in first-call section.");
            var bodyStart = from + heading.Length;
            if (nextHeading is null)
            {
                return firstCall[bodyStart..];
            }

            var to = firstCall.IndexOf(nextHeading, bodyStart, StringComparison.Ordinal);
            Assert.True(to > bodyStart, $"Missing \"{nextHeading}\" after \"{heading}\" in first-call section.");
            return firstCall[bodyStart..to];
        }

        return new FirstCallSections(
            firstCall[..firstCall.IndexOf("1. Engine.", StringComparison.Ordinal)],
            BodyAfter("1. Engine.", "2. Microphone & headphones."),
            BodyAfter("2. Microphone & headphones.", "3. Profile."),
            BodyAfter("3. Profile.", "4. Test in headphones."),
            BodyAfter("5. Virtual microphone and your call app.", "6. Start translating."),
            BodyAfter("4. Test in headphones.", "5. Virtual microphone and your call app."),
            BodyAfter("6. Start translating.", null));
    }

    private sealed record FirstCallSections(string Intro, string Step1, string Step2, string Step3, string CallApp, string Test, string Step6);
}
