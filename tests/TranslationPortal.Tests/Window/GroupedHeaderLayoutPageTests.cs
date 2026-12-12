using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The status header holds two groups — Outgoing and Incoming together on the left, Engine and Profile together on the
/// right — with no dead gap inside either group and no second gap following Profile; no control moves across short and
/// forty-character profile names, Engine states, own-voice carrying, or Listening; and Listening paused and the Engine
/// button are separate pointer targets at 1080 × 580 with the paused control readable and operable at 800 × 580
/// (G1, G6, G13, G16, G25, G26).
/// </summary>
public sealed class GroupedHeaderLayoutPageTests
{
    private const long Total = 4L * 1024 * 1024;
    private const string FortyCharProfile = "Simultaneous Japanese English Gaming Pro";
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    private static string Models(bool ready, bool onDisk, long? arrived = null, string? failure = null) =>
        WindowMessages.LocalModels(new LocalModelsState(ready, onDisk, Total, arrived, failure), removing: false);

    private static string Key(bool stored, bool isChecked) => new JsonObject
    {
        ["type"] = EngineMessages.CloudKeyType,
        ["engine"] = "gemini",
        ["stored"] = stored,
        ["checked"] = stored && isChecked,
        ["lastFour"] = stored ? "WX12" : null,
        ["busy"] = false,
        ["feedback"] = null,
    }.ToJsonString();

    private static string WithEngine(string view, string name, string label, bool isLocal, bool ready)
    {
        var shown = JsonNode.Parse(view)!.AsObject();
        var engine = shown["engine"]!.AsObject();
        engine["name"] = name;
        engine["label"] = label;
        engine["isLocal"] = isLocal;
        engine["ready"] = ready;
        engine["unreadyReason"] = ready ? null : label + " is not ready.";
        engine["savedName"] = name;
        engine["preparingSubject"] = null;
        return shown.ToJsonString();
    }

    [Theory]
    [InlineData(1920, 1009)]
    [InlineData(1280, 800)]
    [InlineData(1080, 580)]
    [InlineData(964, 800)]
    [InlineData(800, 580)]
    public void Header_holds_two_groups_without_shifting_or_overlapping_across_profile_engine_own_voice_and_listening_states(
        int width, int height)
    {
        Assert.Equal(40, FortyCharProfile.Length);
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.ChooseCallApp(CallApp).IsSaved);
        rig.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName,
            format: new AudioFormat(CapturedBlock.SampleRate, 1));
        var shortId = rig.Settings.Current.SelectedProfileId!;
        var longId = rig.Settings.CreateProfile(FortyCharProfile, Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", 900)["accepted"]!);
        rig.Settle();
        var shortOwnVoiceListening = rig.View.ToJsonString();

        Assert.True(rig.Settings.SelectProfile(longId).IsSaved);
        rig.Settle();
        var longOwnVoiceListening = rig.View.ToJsonString();

        Assert.True(rig.Settings.SelectProfile(shortId).IsSaved);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0).IsSaved);
        rig.Settle();
        var shortBase = rig.View.ToJsonString();

        (string Name, string[] Messages, bool OwnVoice)[] states =
        [
            ("short / local ready", [Models(true, true), Key(false, false), WithEngine(shortBase, "local", "Local engine", true, true)], false),
            ("short / local not downloaded + own voice + listening", [Models(false, false), WithEngine(shortOwnVoiceListening, "local", "Local engine", true, false)], true),
            ("40-char / local 36% + own voice + listening", [Models(false, true, arrived: (long)(Total * 0.365)), WithEngine(longOwnVoiceListening, "local", "Local engine", true, false)], true),
            ("40-char / local failed", [Models(false, true, failure: LocalModelDownloadFailure.Network), WithEngine(longOwnVoiceListening, "local", "Local engine", true, false)], true),
            ("short / gemini no key", [Key(false, false), WithEngine(shortOwnVoiceListening, "gemini", "Gemini", false, false)], true),
            ("40-char / gemini unchecked", [Key(true, false), WithEngine(longOwnVoiceListening, "gemini", "Gemini", false, true)], true),
            ("40-char / gemini ready", [Key(true, true), WithEngine(longOwnVoiceListening, "gemini", "Gemini", false, true)], true),
        ];

        var seen = OperateAtCssViewport(width, height, [.. rig.Sent.Select(Deliver)], "", page =>
        {
            var places = new List<(string State, string Place)>();
            var faults = new List<string>();
            foreach (var state in states)
            {
                foreach (var message in state.Messages)
                {
                    page.Deliver(message);
                }

                var report = page.Evaluate<JsonObject>($$"""
                    (() => {
                      const stateName = {{JsonSerializer.Serialize(state.Name)}};
                      const ownVoice = {{(state.OwnVoice ? "true" : "false")}};
                      const issues = [];
                      const header = document.querySelector('header.status');
                      const hBox = header.getBoundingClientRect();
                      const hStyle = getComputedStyle(header);
                      const padRight = parseFloat(hStyle.paddingRight);
                      const mode = header.querySelector('.mode').getBoundingClientRect();
                      const incoming = header.querySelector('.incoming-mode').getBoundingClientRect();
                      const engine = document.getElementById('engine-chip').getBoundingClientRect();
                      const profile = document.getElementById('profile-chip').getBoundingClientRect();
                      const controls = [mode, incoming, engine, profile];
                      for (let i = 1; i < controls.length; i++) {
                        if (controls[i - 1].right > controls[i].left + 0.5) issues.push(stateName + ': header controls overlap or reorder');
                      }
                      const buttons = [...header.querySelectorAll('button')].filter((b) => !b.hidden && b.getClientRects().length);
                      for (const button of buttons) {
                        const r = button.getBoundingClientRect();
                        if (r.left < hBox.left - 0.5 || r.right > hBox.right + 0.5 || r.top < hBox.top - 0.5 || r.bottom > hBox.bottom + 0.5) {
                          issues.push(stateName + ': ' + button.id + ' leaves the header');
                        }
                        for (const other of buttons) {
                          if (other === button) continue;
                          const o = other.getBoundingClientRect();
                          if (Math.min(r.right, o.right) > Math.max(r.left, o.left) + 0.5 && Math.min(r.bottom, o.bottom) > Math.max(r.top, o.top) + 0.5) {
                            issues.push(stateName + ': ' + button.id + ' overlaps ' + other.id);
                          }
                        }
                      }
                      // Two groups: no dead gap inside either group, no second dead gap after Profile.
                      const dirGap = incoming.left - mode.right;
                      const chipGap = profile.left - engine.right;
                      const trailingGap = (hBox.right - padRight) - profile.right;
                      if (dirGap > 18) issues.push(stateName + ': dead gap inside directions group (' + dirGap.toFixed(1) + ' px)');
                      if (chipGap > 18) issues.push(stateName + ': dead gap inside chips group (' + chipGap.toFixed(1) + ' px)');
                      if (trailingGap > 1.5) issues.push(stateName + ': second dead gap follows Profile (' + trailingGap.toFixed(1) + ' px)');
                      if (innerWidth >= 1900) {
                        const middleGap = engine.left - incoming.right;
                        if (middleGap < 200) issues.push(stateName + ': expected one gap between groups at 1920, found ' + middleGap.toFixed(1) + ' px');
                      }
                      // G1 engine name + kind whole; G26 own-voice words whole when carried.
                      for (const id of ['engine-name', 'engine-kind']) {
                        const el = document.getElementById(id);
                        if (!window.standInTextVisible(el) || el.scrollWidth > el.clientWidth + 0.5) issues.push(stateName + ': #' + id + ' is clipped');
                      }
                      if (ownVoice) {
                        const out = document.getElementById('outgoing-now');
                        if (!out.classList.contains('is-own-voice') || !window.standInTextVisible(out) || out.scrollWidth > out.clientWidth + 0.5) {
                          issues.push(stateName + ': G26 own-voice text is missing or clipped');
                        }
                      }
                      const place = [mode, incoming, engine, profile].map((r) => [r.left, r.top, r.width, r.height].map((v) => Math.round(v * 10) / 10).join(',')).join(' | ');
                      return { issues, place };
                    })()
                    """);
                faults.AddRange(report["issues"]!.AsArray().Select(node => (string)node!));
                places.Add((state.Name, (string)report["place"]!));
            }

            return (faults, places);
        });

        Assert.True(seen.faults.Count == 0, string.Join(Environment.NewLine, seen.faults));
        Assert.Single(seen.places.Select(item => item.Place).Distinct());
    }

    [Fact]
    public void Listening_paused_and_Engine_are_separate_pointer_targets_at_1080x580_and_paused_is_operable_at_800x580()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("pass-through", 900)["accepted"]!);
        rig.Settle();
        Assert.False((bool)rig.View["incoming"]!["listeningActive"]!);
        PageStep[] initial = [.. rig.Sent.Select(Deliver)];

        var at1080 = OperateAtCssViewport(1080, 580, initial, "", page =>
        {
            page.Evaluate<bool>("(document.querySelector('#listening-missing .message-close').click(), true)");
            var geometry = page.Evaluate<JsonObject>("""
                (() => {
                  const paused = document.getElementById('listening-blocked-summary');
                  const engine = document.getElementById('engine-chip');
                  const p = paused.getBoundingClientRect();
                  const e = engine.getBoundingClientRect();
                  const overlap = Math.min(p.right, e.right) > Math.max(p.left, e.left) && Math.min(p.bottom, e.bottom) > Math.max(p.top, e.top);
                  return {
                    pausedShown: !paused.hidden && window.standInTextVisible(paused),
                    overlap,
                    gap: e.left - p.right,
                    pausedMid: [p.left + p.width / 2, p.top + p.height / 2],
                    engineMid: [e.left + e.width / 2, e.top + e.height / 2],
                  };
                })()
                """);
            // Real pointer press on Engine opens the Engine menu without triggering Listening paused.
            var eMid = geometry["engineMid"]!.AsArray().Select(n => (double)n!).ToArray();
            page.Move(eMid[0], eMid[1]);
            page.Press(eMid[0], eMid[1]);
            page.Release(eMid[0], eMid[1]);
            var menuOpened = page.Evaluate<bool>("!document.getElementById('engine-menu').hidden && document.getElementById('audio-devices-view').hidden");
            page.Key("Escape", 27);

            // Real pointer press on Listening paused opens Audio to pick a call app.
            var pMid = geometry["pausedMid"]!.AsArray().Select(n => (double)n!).ToArray();
            page.Move(pMid[0], pMid[1]);
            page.Press(pMid[0], pMid[1]);
            page.Release(pMid[0], pMid[1]);
            var openedAudio = page.Evaluate<bool>("!document.getElementById('audio-devices-view').hidden && document.getElementById('engine-menu').hidden");
            return (geometry, menuOpened, openedAudio);
        });

        Assert.True((bool)at1080.geometry["pausedShown"]!, "Listening paused is not readable at 1080×580.");
        Assert.False((bool)at1080.geometry["overlap"]!, $"Listening paused overlaps Engine at 1080×580 (gap {(double)at1080.geometry["gap"]!:0.0} px).");
        Assert.True(at1080.menuOpened, "Clicking Engine at 1080×580 did not open the Engine menu alone.");
        Assert.True(at1080.openedAudio, "Clicking Listening paused at 1080×580 did not open Audio.");

        var at800 = OperateAtCssViewport(800, 580, initial, "", page =>
        {
            page.Evaluate<bool>("(document.querySelector('#listening-missing .message-close').click(), true)");
            var check = page.Evaluate<JsonObject>("""
                (() => {
                  const paused = document.getElementById('listening-blocked-summary');
                  const header = document.querySelector('header.status').getBoundingClientRect();
                  const p = paused.getBoundingClientRect();
                  return {
                    readable: !paused.hidden && window.standInTextVisible(paused) && paused.scrollWidth <= paused.clientWidth + 0.5,
                    inside: p.left >= header.left - 0.5 && p.right <= header.right + 0.5 && p.top >= 0 && p.bottom <= innerHeight,
                    height: p.height,
                  };
                })()
                """);
            page.ClickId("listening-blocked-summary");
            var openedAudio = page.Evaluate<bool>("!document.getElementById('audio-devices-view').hidden");
            return (check, openedAudio);
        });

        Assert.True((bool)at800.check["readable"]!, "Listening paused is not readable at 800×580.");
        Assert.True((bool)at800.check["inside"]!, "Listening paused leaves the header at 800×580.");
        Assert.True((double)at800.check["height"]! >= 24, $"Listening paused target height is {(double)at800.check["height"]!:0.0} px at 800×580.");
        Assert.True(at800.openedAudio, "Clicking Listening paused at 800×580 did not open Audio.");
    }
}
