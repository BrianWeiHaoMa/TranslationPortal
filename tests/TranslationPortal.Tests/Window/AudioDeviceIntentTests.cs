using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>Audio device choices and the headphone test through the page's messages and the running app (G14, G23, G33).</summary>
public sealed class AudioDeviceIntentTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rechoosing_a_listed_microphone_in_Audio_retries_it_and_reconnects_the_meter(bool windowsDefault)
    {
        using var app = new AppRig();
        var mic = app.Edge.AddMicrophone("mic", "Desk");
        mic.Sound = _ => 0.5f;
        mic.RefusesToStart = true;
        app.Edge.SetDefault(TranslationPortal.Audio.Edge.EndpointFlow.Capture, mic);
        app.PageLoaded();
        app.PageShowsMicrophoneChooser(1);
        void Choose(long id)
        {
            var args = windowsDefault ? new JsonObject { ["windowsDefault"] = "true" } : new JsonObject { ["endpointId"] = "mic" };
            AssertAccepted(app.PageAsks(id, "choose-microphone", args));
            app.Settle();
        }

        Choose(1);
        Assert.False((bool)app.View["microphone"]!["present"]!);
        var attempts = mic.Streams.Count;
        Choose(2);
        Assert.Equal(attempts + 1, mic.Streams.Count);
        Assert.False((bool)app.View["microphone"]!["present"]!);

        mic.RefusesToStart = false;
        using (app.DenyCreatingSettingsFiles())
        {
            AssertRefused(Ask(app, 3, "choose-microphone", "mic"));
        }

        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        app.Settle();
        Assert.Equal(attempts + 1, mic.Streams.Count);
        Choose(4);
        Assert.True((bool)app.View["microphone"]!["present"]!);
        var stream = mic.Stream;
        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.7).IsSaved);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Same(stream, mic.Stream);
        Assert.True(stream!.IsRunning);
        Assert.Contains(app.MicrophoneLevelsSent, level => (double)level["peak"]! > 0.4);
    }

    [Theory]
    [InlineData("microphone")]
    [InlineData("headphones")]
    public void The_page_lists_active_Windows_choices_of_the_right_kind_excluding_the_virtual_cable(string device)
    {
        using var rig = new AppRig();
        var first = AddEndpoint(rig.Edge, device, "device-1", "USB Headset");
        var second = AddEndpoint(rig.Edge, device, "device-2", "Desk Audio");
        AddEndpoint(rig.Edge, device == "microphone" ? "headphones" : "microphone", "other-flow", "Other Audio");
        rig.PageLoaded();

        AssertOptions(rig.View, device, first, second);

        first.Remove();
        rig.Settle();
        AssertOptions(rig.View, device, second);

        first.Return();
        rig.Settle();
        AssertOptions(rig.View, device, first, second);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("microphone")]
    [InlineData("headphones")]
    public async Task The_page_can_choose_both_devices_and_the_next_start_uses_the_saved_choices(string? missingAtStartup)
    {
        using var rig = new AppRig();
        AddEndpoint(rig.Edge, "microphone", "mic-1", "Desk microphone");
        AddEndpoint(rig.Edge, "headphones", "headphones-1", "Desk headphones");
        var microphone = AddEndpoint(rig.Edge, "microphone", "mic-2", "USB microphone");
        var headphones = AddEndpoint(rig.Edge, "headphones", "headphones-2", "USB headphones");
        (string Device, StandInEndpoint Chosen)[] choices = [("microphone", microphone), ("headphones", headphones)];
        rig.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        rig.PageShowsMicrophoneChooser(1);
        rig.Settle();

        AssertAccepted(Ask(rig, 1, "choose-microphone", microphone.Endpoint.Id));
        AssertAccepted(Ask(rig, 2, "choose-headphones", headphones.Endpoint.Id));
        foreach (var (device, chosen) in choices)
        {
            AssertChoice(rig.View, device, chosen.Endpoint.Name, chosen.Endpoint.Id, present: true);
            Assert.True(chosen.Stream?.IsRunning == true);
        }

        rig.Parts.Shutdown();
        var reopened = SettingsStore.Open(rig.Settings.Folder);
        var clock = new StandInClock();
        var edge = new StandInAudioEdge(clock);
        var available = choices.Select(choice =>
        {
            var (device, chosen) = choice;
            Assert.Equal(ToChoice(chosen), SavedChoice(reopened, device));
            // Windows can give the same device a new endpoint identifier.
            var returned = device == missingAtStartup ? null : AddEndpoint(edge, device, $"new-{device}-id", chosen.Endpoint.Name);
            return (device, chosen, returned);
        }).ToArray();
        using var windowThread = new StandInWindowThread();
        var host = new WindowHost(windowThread.Post, new StandInColourMode(), new StandInFileNaming());
        var views = new List<JsonObject>();
        windowThread.Run(() => host.ConnectPage(json =>
        {
            var message = JsonNode.Parse(json)!.AsObject();
            if ((string?)message["type"] == WindowMessages.ViewType)
            {
                views.Add(message);
            }
        }));

        var restarted = RunningParts.Start(
            clock,
            reopened,
            (_, listener) => AudioRouter.Start(edge, listener),
            (clock, settings, receiver) => HotkeysPart.Start(new StandInKeyboardEdge(), clock, settings, receiver),
            [new ScriptedEngine(EngineName.Local), new ScriptedEngine(EngineName.Gemini)],
            host);
        try
        {
            windowThread.Run(() => host.Receive("""{"type":"loaded"}"""));
            await restarted.Directions.Drained();
            windowThread.Drain();
            foreach (var (device, chosen, initiallyAvailable) in available)
            {
                var returned = initiallyAvailable;
                if (returned is null)
                {
                    AssertChoice(views[^1], device, chosen.Endpoint.Name, endpointId: null, present: false);
                    returned = AddEndpoint(edge, device, $"new-{device}-id", chosen.Endpoint.Name);
                    await restarted.Directions.Drained();
                    windowThread.Drain();
                }

                AssertChoice(views[^1], device, chosen.Endpoint.Name, returned.Endpoint.Id, present: true);
                // A run resting in off opens the microphone only when something needs it.
                AssertRunningUnlessMicrophone(device, returned);
                returned.Remove();
                await restarted.Directions.Drained();
                windowThread.Drain();
                AssertChoice(views[^1], device, chosen.Endpoint.Name, endpointId: null, present: false);
                returned.Return();
                await restarted.Directions.Drained();
                windowThread.Drain();
                AssertChoice(views[^1], device, chosen.Endpoint.Name, returned.Endpoint.Id, present: true);
                AssertRunningUnlessMicrophone(device, returned);
                Assert.Equal(ToChoice(chosen), SavedChoice(SettingsStore.Open(reopened.Folder), device));
            }
        }
        finally
        {
            restarted.Shutdown();
        }
    }

    [Theory]
    [InlineData("microphone", true)]
    [InlineData("microphone", false)]
    [InlineData("headphones", true)]
    [InlineData("headphones", false)]
    public void An_unsaved_choice_leaves_the_file_running_device_and_window_unchanged(string device, bool denyCreate)
    {
        using var rig = new AppRig();
        var saved = AddEndpoint(rig.Edge, device, "device-1", "Desk Audio");
        var requested = AddEndpoint(rig.Edge, device, "device-2", "USB Headset");
        var choice = ToChoice(saved);
        var seeded = device == "microphone" ? rig.Settings.ChooseMicrophone(choice) : rig.Settings.ChooseHeadphones(choice);
        Assert.True(seeded.IsSaved);
        rig.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        rig.PageShowsMicrophoneChooser(1);
        rig.Settle();
        var savedStream = saved.Stream;
        Assert.True(savedStream?.IsRunning == true);
        var before = rig.ViewsSent.Count;
        var path = Path.Combine(rig.Settings.Folder, SettingsStore.FileName);
        var bytes = File.ReadAllBytes(path);

        JsonObject answer;
        // A deny-create ACL prevents writing the replacement. A read handle prevents the subsequent move.
        using (denyCreate ? rig.DenyCreatingSettingsFiles() : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            answer = Ask(rig, 1, $"choose-{device}", requested.Endpoint.Id);
        }

        Assert.False((bool)answer["accepted"]!, answer.ToJsonString());
        Assert.Equal("The change could not be saved.", (string?)answer["reason"]);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Equal(choice, SavedChoice(SettingsStore.Open(rig.Settings.Folder), device));
        Assert.Same(savedStream, saved.Stream);
        Assert.True(savedStream.IsRunning);
        Assert.DoesNotContain(requested.Endpoint.Id, rig.Edge.Opened);
        rig.PageLoaded();
        Assert.All(rig.ViewsSent.Skip(before), view => AssertChoice(view, device, choice.Name, choice.Id, present: true));
    }

    [Fact]
    public void The_headphone_test_plays_on_the_chosen_headphones_only()
    {
        using var rig = new AppRig();
        var other = rig.Edge.AddHeadphones("other-headphones", "Other Headphones");
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(Signals.NonSilent(headphones.HandedToEveryStream));

        AssertAccepted(Ask(rig, 1, "play-headphone-test"));
        rig.Advance(TimeSpan.FromSeconds(1));

        var playedSamples = checked((int)headphones.PlayedFrames * headphones.Format.Channels);
        Assert.NotEmpty(Signals.NonSilent(headphones.Handed.Take(playedSamples)));
        Assert.Empty(Signals.NonSilent(other.HandedToEveryStream));
        Assert.Empty(rig.ClipFrames());
        Assert.Empty(rig.EntriesSent);
    }

    [Fact]
    public void A_device_intent_saves_the_current_Windows_name_and_refuses_stale_or_wrong_kind_identifiers()
    {
        using var rig = new AppRig();
        var microphone = rig.Edge.AddMicrophone("microphone", "Old name");
        var headphones = rig.Edge.AddHeadphones();
        var removed = rig.Edge.AddMicrophone("removed-mic", "Gone");
        rig.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        rig.PageShowsMicrophoneChooser(1);
        rig.Settle();
        removed.Remove();
        rig.Settle();
        microphone.Rename("Windows microphone name", notify: false);
        Assert.Equal("Old name", (string?)rig.View["microphone"]!["options"]![0]!["name"]);

        AssertAccepted(Ask(rig, 1, "choose-microphone", microphone.Endpoint.Id, suppliedName: "A page-supplied name"));
        var path = Path.Combine(rig.Settings.Folder, SettingsStore.FileName);
        var saved = File.ReadAllBytes(path);
        Assert.Equal(ToChoice(microphone), SettingsStore.Open(rig.Settings.Folder).Current.Microphone);

        AssertRefused(Ask(rig, 2, "choose-microphone", removed.Endpoint.Id));
        AssertRefused(Ask(rig, 3, "choose-microphone", headphones.Endpoint.Id));
        AssertRefused(Ask(rig, 4, "choose-headphones", microphone.Endpoint.Id));
        AssertRefused(Ask(rig, 5, "choose-microphone", rig.Edge.CableRecording!.Endpoint.Id));
        AssertRefused(Ask(rig, 6, "choose-headphones", rig.Cable!.Endpoint.Id));
        AssertRefused(Ask(rig, 7, "choose-headphones", rig.Edge.CableRecording.Endpoint.Id));
        AssertRefused(Ask(rig, 8, "choose-microphone", rig.Cable.Endpoint.Id));
        AssertRefused(Ask(rig, 9, "choose-microphone", endpointId: null));
        Assert.Equal(saved, File.ReadAllBytes(path));
        Assert.True(microphone.Stream!.IsRunning);
    }

    [Fact]
    public void A_rename_is_shown_as_an_updated_option_without_resaving_the_choice()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        var original = ToChoice(microphone);
        var stream = microphone.Stream;
        rig.PageLoaded();

        microphone.Rename("Renamed microphone");
        rig.Settle();

        AssertOptions(rig.View, "microphone", microphone);
        AssertChoice(rig.View, "microphone", original.Name, original.Id, present: true);
        Assert.Same(stream, microphone.Stream);
        Assert.Equal(original, SettingsStore.Open(rig.Settings.Folder).Current.Microphone);
    }

    [Theory]
    [InlineData("microphone")]
    [InlineData("headphones")]
    public void A_returned_device_which_cannot_start_never_inherits_its_fallbacks_presence(string device)
    {
        using var rig = new AppRig();
        const string name = "USB Headset";
        var original = AddEndpoint(rig.Edge, device, "original-id", name);
        original.Remove();
        var fallback = AddEndpoint(rig.Edge, device, "fallback-id", name);
        var choice = ToChoice(original);
        var seeded = device == "microphone" ? rig.Settings.ChooseMicrophone(choice) : rig.Settings.ChooseHeadphones(choice);
        Assert.True(seeded.IsSaved);
        rig.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        rig.PageShowsMicrophoneChooser(1);
        rig.Settle();
        rig.Settle();
        AssertChoice(rig.View, device, name, fallback.Endpoint.Id, present: true);
        var before = rig.ViewsSent.Count;

        original.RefusesToOpen = true;
        original.Return();
        rig.Settle();

        AssertChoice(rig.View, device, name, original.Endpoint.Id, present: false);
        Assert.DoesNotContain(rig.ViewsSent.Skip(before), view =>
            (string?)view[device]!["endpointId"] == original.Endpoint.Id && (bool)view[device]!["present"]!);
        Assert.False(fallback.Stream!.IsRunning);
    }

    [Fact]
    public void A_test_without_chosen_headphones_is_refused_and_never_plays_after_a_choice()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var answer = Ask(rig, 1, "play-headphone-test");
        AssertRefused(answer);
        Assert.Contains("Choose", (string?)answer["reason"], StringComparison.Ordinal);

        var headphones = rig.MakeHeadphonesPresent();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.NotEmpty(headphones.HandedToEveryStream);
        Assert.Empty(Signals.NonSilent(headphones.HandedToEveryStream));
        Assert.Empty(rig.ClipFrames());
    }

    private static StandInEndpoint AddEndpoint(StandInAudioEdge edge, string device, string id, string name) =>
        device == "microphone" ? edge.AddMicrophone(id, name) : edge.AddHeadphones(id, name);

    private static DeviceChoice ToChoice(StandInEndpoint endpoint) => new(endpoint.Endpoint.Id, endpoint.Endpoint.Name);

    private static DeviceChoice? SavedChoice(SettingsStore settings, string device) =>
        device == "microphone" ? settings.Current.Microphone : settings.Current.Headphones;

    private static void AssertOptions(JsonObject view, string device, params StandInEndpoint[] endpoints)
    {
        var shown = Assert.IsType<JsonObject>(view[device]);
        var options = Assert.IsType<JsonArray>(shown["options"]);
        var actual = options.Select(option => ((string?)option?["id"], (string?)option?["name"]));
        var expected = endpoints.Select(endpoint => ((string?)endpoint.Endpoint.Id, (string?)endpoint.Endpoint.Name));
        Assert.Equal(expected.OrderBy(option => option.Item1, StringComparer.Ordinal), actual.OrderBy(option => option.Item1, StringComparer.Ordinal));
    }

    private static void AssertChoice(JsonObject view, string device, string name, string? endpointId, bool present)
    {
        var shown = Assert.IsType<JsonObject>(view[device]);
        Assert.Equal(name, (string?)shown["name"]);
        Assert.True(shown.ContainsKey("endpointId"));
        Assert.Equal(endpointId, (string?)shown["endpointId"]);
        Assert.Equal(present, (bool?)shown["present"]);
    }

    private static JsonObject Ask(AppRig rig, long id, string name, string? endpointId = null, string? suppliedName = null)
    {
        var arguments = new JsonObject();
        if (endpointId is not null)
        {
            arguments["endpointId"] = endpointId;
        }

        if (suppliedName is not null)
        {
            arguments["name"] = suppliedName;
        }

        var intent = new JsonObject
        {
            ["type"] = "intent",
            ["id"] = id,
            ["name"] = name,
            ["arguments"] = arguments,
        };
        rig.PageSays(intent.ToJsonString());
        rig.Settle();
        return Assert.Single(rig.Sent.Select(json => JsonNode.Parse(json)!.AsObject()),
            message => (string?)message["type"] == WindowMessages.AnswerType && (long?)message["id"] == id);
    }

    private static void AssertAccepted(JsonObject answer) => Assert.True((bool)answer["accepted"]!, answer.ToJsonString());

    private static void AssertRunningUnlessMicrophone(string device, StandInEndpoint endpoint)
    {
        if (device == "microphone")
        {
            Assert.Empty(endpoint.Streams);
        }
        else
        {
            Assert.True(endpoint.Stream?.IsRunning == true);
        }
    }

    private static void AssertRefused(JsonObject answer)
    {
        Assert.False((bool)answer["accepted"]!, answer.ToJsonString());
        Assert.False(string.IsNullOrWhiteSpace((string?)answer["reason"]));
    }
}
