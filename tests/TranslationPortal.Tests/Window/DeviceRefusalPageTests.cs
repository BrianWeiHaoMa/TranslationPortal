using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class DeviceRefusalPageTests
{
    [Theory]
    [InlineData("microphone-choice", "nav-audio-devices", "choose-microphone")]
    [InlineData("headphones-choice", "nav-audio-devices", "choose-headphones")]
    [InlineData("use-windows-default-devices", "nav-session", "use-windows-default-devices")]
    [InlineData("open-mic-test", "nav-outgoing", "open-mic-preview")]
    public void Device_refusal_is_announced_once_and_leaves_with_its_view(string control, string view, string intent)
    {
        using var app = new AppRig();
        var defaults = view == "nav-session";
        var timing = control == "open-mic-test";
        var microphone = defaults ? app.Edge.AddMicrophone("default-mic", "Default microphone") : app.MakeEverythingPresent();
        var headphones = defaults ? app.Edge.AddHeadphones() : app.MakeHeadphonesPresent();
        var candidate = control switch
        {
            "microphone-choice" => app.Edge.AddMicrophone("spare-mic", "Spare microphone"),
            "headphones-choice" => app.Edge.AddHeadphones("spare-headphones", "Spare headphones"),
            _ => null,
        };
        if (defaults)
        {
            app.Edge.SetDefault(EndpointFlow.Capture, microphone);
            app.Edge.SetDefault(EndpointFlow.Render, headphones);
        }

        app.PageLoaded();
        var path = Path.Combine(app.Settings.Folder, SettingsStore.FileName);
        var saved = File.Exists(path) ? File.ReadAllBytes(path) : null;
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)ThemePage.Choose(app, "dark", 900)["accepted"]!);
        }

        var initial = app.Sent;
        var saveFailure = initial.Select(text => JsonNode.Parse(text)).Last(message => (string?)message?["type"] == "save-feedback");
        var problem = (string)saveFailure!["text"]!;
        OperateAtCssViewport(1280, 800, [.. initial.Select(Deliver)], "", page =>
        {
            var delivered = initial.Count;
            var posted = 0;
            page.ClickId(view);
            Relay();
            var before = app.Settings.Current;
            var prior = page.Intents().Length;
            Refuse(page, control, app, candidate, microphone);
            var ask = JsonNode.Parse(Assert.Single(page.Intents().Skip(prior)))!;
            Assert.Equal(intent, (string?)ask["name"]);
            app.Settle();
            var at = app.Sent.Count;
            Relay();
            var answer = Assert.Single(app.Sent.Skip(at).Select(text => JsonNode.Parse(text)),
                message => (string?)message?["type"] == "answer" && (long?)message?["id"] == (long?)ask["id"]);
            Assert.False((bool)answer!["accepted"]!);
            var reason = timing ? "The microphone could not be opened." : (string)answer["reason"]!;
            Assert.False(string.IsNullOrWhiteSpace(reason));
            Assert.Equal(before, app.Settings.Current);
            Assert.Equal(saved, File.Exists(path) ? File.ReadAllBytes(path) : null);

            var whenRefused = Feedback(page, reason, problem);
            Assert.True(page.Evaluate<bool>($"document.getElementById('{control}').getAttribute('aria-describedby').split(' ').some(id => document.getElementById(id)?.textContent.includes({JsonSerializer.Serialize(reason)}))"));
            page.ClickId("nav-general");
            Relay();
            var afterLeaving = Feedback(page, reason, problem);
            page.ClickId(view);
            Relay();
            Assert.Equal("1/1/1;0/0/1;0/0/1", $"{whenRefused};{afterLeaving};{Feedback(page, reason, problem)}");
            return true;

            void Relay()
            {
                var messages = page.Evaluate<string[]>("window.standInPosted.filter(text => ['intent', 'open-mic-meter-visit', 'microphone-chooser'].includes(JSON.parse(text).type))");
                foreach (var message in messages.Skip(posted)) app.PageSays(message);
                posted = messages.Length;
                app.Settle();
                var sent = app.Sent;
                foreach (var message in sent.Skip(delivered)) page.Deliver(message);
                delivered = sent.Count;
            }
        });
    }

    private static void Refuse(PointerSession page, string control, AppRig app, StandInEndpoint? candidate, StandInEndpoint microphone)
    {
        if (candidate is not null)
        {
            var option = JsonSerializer.Serialize(candidate.Endpoint.Id);
            Assert.True(page.Evaluate<bool>($$"""
                (() => {
                  const select = document.getElementById('{{control}}');
                  if (select.disabled) return false;
                  select.value = {{option}};
                  if (select.value !== {{option}}) return false;
                  select.dispatchEvent(new Event('change', { bubbles: true }));
                  return true;
                })()
                """));
            candidate.Remove();
            return;
        }

        page.ClickId(control);
        if (control == "open-mic-test")
        {
            microphone.RefusesToOpen = true;
        }
        else
        {
            app.Edge.SetDefault(EndpointFlow.Render, null);
        }
    }

    [Fact]
    public void A_test_sound_refusal_expires_even_when_answered_after_leaving_Audio()
    {
        using var app = new AppRig();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        PageStep[] click = [.. app.Sent.Select(Deliver), Click("nav-audio-devices"), Click("headphone-test")];
        var ask = Assert.Single(Run(click).Posted.Select(text => JsonNode.Parse(text)!), m => (string?)m["type"] == "intent");
        var start = app.Sent.Count;
        headphones.Remove();
        app.Settle();
        app.PageSays(ask.ToJsonString());
        var replies = app.Sent.Skip(start).ToArray();
        var answer = JsonNode.Parse(replies.Last(m => (string?)JsonNode.Parse(m)!["type"] == "answer"))!;
        var reason = (string)answer["reason"]!;
        Assert.Equal(reason, Run([.. click, .. replies.Select(Deliver)]).TextOf("headphone-test-feedback"));
        var after = Run([.. click, Click("nav-general"), .. replies.Select(Deliver), Click("nav-audio-devices")]);
        Assert.NotEqual(reason, after.TextOf("headphone-test-feedback"));
        Assert.NotEmpty(after.TextOf("headphone-test-feedback"));
        Assert.True(after.IsHidden("note"));
        var returned = Run([.. click, Click("nav-general"), Click("nav-audio-devices"), .. replies.Select(Deliver)]);
        Assert.Equal(after.TextOf("headphone-test-feedback"), returned.TextOf("headphone-test-feedback"));
        Assert.True(returned.IsHidden("note"));
    }

    [Fact]
    public void Test_timing_failure_and_answer_arriving_after_a_return_belong_only_to_the_old_visit()
    {
        using var app = new AppRig();
        var mic = app.MakeEverythingPresent();
        app.PageLoaded();
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            var visit = page.Evaluate<string>("window.standInPosted.find(text => JSON.parse(text).type === 'open-mic-meter-visit')");
            app.PageSays(visit);
            app.Settle();
            mic.RefusesToOpen = true;
            page.ClickId("open-mic-test");
            var start = app.Sent.Count;
            app.PageSays(Assert.Single(page.Intents()));
            app.Settle();
            var pending = app.Sent.Skip(start).ToArray();
            const string failure = "The microphone could not be opened.";
            Assert.Contains(pending, text => (string?)JsonNode.Parse(text)!["openMicPreview"]?["failure"] == failure);
            page.ClickId("nav-general");
            page.ClickId("nav-outgoing");
            foreach (var message in pending)
            {
                page.Deliver(message);
                Assert.NotEqual(failure, page.TextOf("open-mic-meter-note"));
                Assert.NotEqual(failure, page.TextOf("note-text"));
            }

            return true;
        });
    }

    [Fact]
    public void A_timing_start_refused_by_a_mode_change_keeps_its_reason_through_an_unrelated_save()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            app.PageSays(page.Evaluate<string>("window.standInPosted.find(text => JSON.parse(text).type === 'open-mic-meter-visit')"));
            page.ClickId("open-mic-test");
            var start = app.Sent.Count;
            Assert.True((bool)app.PageAsks("pass-through", 900)["accepted"]!);
            app.PageSays(Assert.Single(page.Intents()));
            var reason = (string)app.Sent.Select(text => JsonNode.Parse(text)!).Last(m => (string?)m["type"] == "answer")["reason"]!;
            Assert.Contains("Pass-through", reason, StringComparison.Ordinal);
            Assert.True(app.Settings.SetOutgoingVoiceVolume(0.7).IsSaved);
            app.Settle();
            foreach (var message in app.Sent.Skip(start)) page.Deliver(message);
            Assert.Equal(reason, page.TextOf("open-mic-meter-note"));
            Assert.True((bool)app.PageAsks("off", 901)["accepted"]!);
            app.Settle();
            page.Deliver(app.View.ToJsonString());
            Assert.NotEqual(reason, page.TextOf("open-mic-meter-note"));
            return true;
        });
    }

    [Fact]
    public void A_late_defaults_answer_expires_on_departure_even_after_return_or_reload_and_keeps_an_unrelated_note()
    {
        using var app = new AppRig();
        app.Edge.SetDefault(EndpointFlow.Capture, app.Edge.AddMicrophone("mic", "Desk"));
        app.Edge.SetDefault(EndpointFlow.Render, app.Edge.AddHeadphones());
        app.PageLoaded();
        PageStep[] click = [.. app.Sent.Select(Deliver), Click("use-windows-default-devices")];
        var ask = Assert.Single(Run(click).Posted.Select(text => JsonNode.Parse(text)!), m => (string?)m["type"] == "intent");
        app.Edge.SetDefault(EndpointFlow.Capture, null);
        var start = app.Sent.Count;
        app.PageSays(ask.ToJsonString());
        var replies = app.Sent.Skip(start).ToArray();
        var answer = JsonNode.Parse(replies.Last(m => (string?)JsonNode.Parse(m)!["type"] == "answer"))!;
        Assert.False((bool)answer["accepted"]!);
        var reason = (string)answer["reason"]!;
        var other = Deliver(WindowMessages.Answer(900, IntentAnswer.No("Another action failed.")));
        var page = Run([.. click, other, Click("nav-general"), Click("nav-session"), .. replies.Select(Deliver)]);
        Assert.Equal("Another action failed.", page.TextOf("note-text"));
        Assert.DoesNotContain(reason, page.TextOf("save-feedback-text"), StringComparison.Ordinal);
        Assert.DoesNotContain(reason, page.TextOf("session-readiness"), StringComparison.Ordinal);
        Assert.Empty(page.TextOf("use-windows-default-devices-refusal"));

        // When the setup row is no longer on screen during this visit, the answer still needs a renderer.
        OperateAtCssViewport(1280, 800, click, "", live =>
        {
            foreach (var reply in replies)
            {
                if ((string?)JsonNode.Parse(reply)!["type"] == "answer")
                {
                    Assert.True(live.Evaluate<bool>("document.getElementById('session-readiness').hidden = true"));
                }

                live.Deliver(reply);
            }
            Assert.Equal(reason, live.TextOf("use-windows-default-devices-refusal"));
            Assert.True(live.Evaluate<bool>("document.getElementById('use-windows-default-devices-refusal').checkVisibility()"));
            return true;
        });

        var reloaded = app.Sent.Count;
        app.PageLoaded();
        Assert.DoesNotContain(app.Sent.Skip(reloaded), text => text.Contains(reason, StringComparison.Ordinal));
    }

    [Fact]
    public void Saving_devices_individually_supersedes_an_unsaved_defaults_shortcut()
    {
        using var app = new AppRig();
        app.Edge.SetDefault(EndpointFlow.Capture, app.Edge.AddMicrophone("mic", "Desk"));
        app.Edge.SetDefault(EndpointFlow.Render, app.Edge.AddHeadphones("hp", "Headphones"));
        app.PageLoaded();
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)app.PageAsks(1, "use-windows-default-devices")["accepted"]!);
        }
        Assert.True((bool)app.PageAsks(2, "choose-microphone", new JsonObject { ["endpointId"] = "mic" })["accepted"]!);
        Assert.True((bool)app.PageAsks(3, "choose-headphones", new JsonObject { ["endpointId"] = "hp" })["accepted"]!);
        var saved = app.Sent.Select(text => JsonNode.Parse(text)!).Last(m => (string?)m["type"] == "save-feedback");
        Assert.Empty(saved["refusalOccurrences"]!.AsArray());
        var start = app.Sent.Count;
        app.PageLoaded();
        Assert.DoesNotContain(app.Sent.Skip(start), text => (string?)JsonNode.Parse(text)!["type"] == "save-feedback");
    }

    [Fact]
    public void Equal_write_failures_have_separate_occurrences_and_replay_without_claiming_new_page_requests()
    {
        using var app = new AppRig();
        var mic = app.Edge.AddMicrophone("mic", "Desk");
        app.PageLoaded();
        PageStep[] pick = [.. app.Sent.Select(Deliver), Click("nav-audio-devices"), ChooseOption("microphone-choice", mic.Endpoint.Id)];
        var ask = Assert.Single(Run(pick).Posted.Select(text => JsonNode.Parse(text)!), m => (string?)m["type"] == "intent");
        var before = app.Sent.Count;
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)ThemePage.Choose(app, "dark", 900)["accepted"]!);
            app.PageSays(ask.ToJsonString());
        }

        var sent = app.Sent.Skip(before).Select(text => JsonNode.Parse(text)!).ToList();
        var save = sent.Last(message => (string?)message["type"] == "save-feedback");
        Assert.Equal((long)ask["id"]!, (long)save["refusedRequest"]!);
        Assert.Equal(2, save["refusalOccurrences"]!.AsArray().DistinctBy(node => node!.ToString()).Count());
        Assert.True(sent.IndexOf(save) < sent.FindIndex(m => (string?)m["type"] == "answer" && (long?)m["id"] == (long?)ask["id"]));
        OperateAtCssViewport(1280, 800, pick, "", page =>
        {
            foreach (var message in sent)
            {
                if (message == save)
                {
                    Assert.True(page.Evaluate<bool>("Boolean(window.priorSave = document.getElementById('save-feedback-text').firstChild)"));
                }
                page.Deliver(message.ToJsonString());
            }
            const string words = "The change could not be saved.";
            Assert.Equal(words, page.TextOf("save-feedback-text"));
            Assert.Equal("1/1/1", Feedback(page, words, words));
            Assert.True(page.Evaluate<bool>("document.getElementById('save-feedback-text').firstChild !== window.priorSave"));
            return true;
        });

        var start = app.Sent.Count;
        app.PageLoaded();
        var replay = Assert.Single(app.Sent.Skip(start).Select(text => JsonNode.Parse(text)!), m => (string?)m["type"] == "save-feedback");
        Assert.Null(replay["refusedRequest"]);
        Assert.True(JsonNode.DeepEquals(save["refusalOccurrences"], replay["refusalOccurrences"]));
        Assert.True((bool)ThemePage.Choose(app, "light", 901)["accepted"]!);
        var remaining = app.Sent.Select(text => JsonNode.Parse(text)!).Last(m => (string?)m["type"] == "save-feedback");
        Assert.Single(remaining["refusalOccurrences"]!.AsArray());
        Assert.Equal((string?)save["text"], (string?)remaining["text"]);
    }

    // Count rendered copies, those in live regions, and the independent save banner.
    private static string Feedback(PointerSession page, string reason, string saveFailure) => page.Evaluate<string>($$"""
        (() => {
          const visible = node => node.checkVisibility({ visibilityProperty: true, opacityProperty: true });
          const reasons = [];
          const text = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
          while (text.nextNode()) {
            const { parentElement, data } = text.currentNode;
            if (!data.includes({{JsonSerializer.Serialize(reason)}}) || parentElement.closest('[id^="stand-in-"]')) continue;
            const range = document.createRange();
            range.selectNodeContents(text.currentNode);
            if (visible(parentElement) && range.getClientRects().length) reasons.push(parentElement);
          }
          const live = reasons.filter(node => !node.closest('[aria-hidden="true"], [inert]') &&
            node.closest('[role="alert"], [role="status"], [aria-live="polite"], [aria-live="assertive"]'));
          const save = document.getElementById('save-feedback-text');
          const kept = save && visible(save) && save.innerText.includes({{JsonSerializer.Serialize(saveFailure)}});
          return [reasons.length, live.length, Number(Boolean(kept))].join('/');
        })()
        """);
}
