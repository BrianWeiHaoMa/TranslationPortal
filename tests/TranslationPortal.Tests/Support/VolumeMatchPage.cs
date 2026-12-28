using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The shipped page beside the composed app for Match my volume: what each posts reaches the other when the check says
/// so, acknowledgments included, so a check can also hold a view back and press what an earlier one showed.
/// </summary>
internal sealed class VolumeMatchPage
{
    public const string Toggle = "open-volume-match", Start = "volume-match-start", Cancel = "volume-match-cancel",
        Preview = "volume-match-preview", Stop = "volume-match-stop", Apply = "volume-match-apply", Undo = "volume-match-undo",
        Status = "volume-match-status", Refusal = "volume-match-refusal", FromSession = "session-volume-match";

    private readonly PointerSession page;
    private int posted;
    private int delivered;

    private VolumeMatchPage(AppRig app, PointerSession page, (StandInEndpoint Microphone, StandInEndpoint? Headphones) devices, int delivered)
    {
        App = app;
        this.page = page;
        (Microphone, Headphones) = devices;
        this.delivered = delivered;
    }

    public AppRig App { get; }

    public PointerSession Page => page;

    public StandInEndpoint Microphone { get; set; }

    public StandInEndpoint? Headphones { get; }

    /// <summary>The translated voice at 40%, the monitor at 60%, and every sound off, so the headphones carry only voices.</summary>
    public static (StandInEndpoint Microphone, StandInEndpoint? Headphones) Ready(AppRig app, double original = 0.5, bool headphones = true)
    {
        var microphone = app.MakeEverythingPresent(new(16_000, 1));
        var heard = headphones ? app.MakeHeadphonesPresent() : null;

        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.4).IsSaved);
        Assert.True(app.Settings.SetOutgoingOriginalVolume(original).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.6).IsSaved);
        Assert.True(app.Settings.SetSoundEffectsSilenced(true).IsSaved);
        app.Settle();
        return (microphone, heard);
    }

    public static void Operate(AppRig app, (StandInEndpoint Microphone, StandInEndpoint? Headphones) devices, Action<VolumeMatchPage> act, int width = 1280, int height = 800)
    {
        app.PageLoaded();
        var before = app.Sent;
        OperateAtCssViewport(width, height, [.. before.Select(Deliver)], "", session =>
        {
            var page = new VolumeMatchPage(app, session, devices, before.Count);
            page.Relay();
            act(page);
            return true;
        });
    }

    /// <summary>Hands over what each side has for the other until neither says more.</summary>
    public void Relay()
    {
        do
        {
            HandToApp();
            HandToPage();
        }
        while (Posted().Length > posted);
    }

    /// <summary>What the page posted reaches the app; what the app then sends waits.</summary>
    public void HandToApp()
    {
        foreach (var message in Posted().Skip(posted).ToArray())
        {
            posted++;
            if ((string?)JsonNode.Parse(message)!["type"] != WindowMessages.LoadedType)
            {
                App.PageSays(message);
            }
        }

        App.Settle();
    }

    public void HandToPage()
    {
        App.Settle();
        var sent = App.Sent;
        for (; delivered < sent.Count; delivered++)
        {
            page.Deliver(sent[delivered]);
        }
    }

    public void Click(string id)
    {
        Assert.True(Shows(id), $"#{id} is not on screen: {Panel()}");
        page.ClickId(id);
    }

    public void Press(string id)
    {
        Click(id);
        Relay();
    }

    public void OpenPanel()
    {
        page.ClickId("nav-outgoing");
        Press(Toggle);
    }

    /// <summary>Starts the one-sentence test and waits until it can hear.</summary>
    public void StartTest()
    {
        Press(Start);
        App.WaitForView(view => (bool)view["volumeMatch"]!["awaitingHold"]! || (bool)view["volumeMatch"]!["awaitingSpeech"]!);
        Relay();
    }

    /// <summary>Holds the key and says one sentence to whatever listens, which after a refused start may be nothing.</summary>
    public void Speak(float level = 0.125f)
    {
        App.Keyboard.Down(KeyboardKey.F8);
        App.Settle();
        if (Microphone.Stream is { IsRunning: true })
        {
            Microphone.Feed(VolumeMatchRig.Phrase(level));
        }

        App.Advance(TimeSpan.FromMilliseconds(300));
        App.Keyboard.Up(KeyboardKey.F8);
        App.Settle();
        App.Advance(TimeSpan.FromMilliseconds(50));
        Relay();
    }

    /// <summary>The engine's three steps, each entry shown and acknowledged by the page, and the voice heard whole.</summary>
    public void Voice(string recognized = "みぎにてきがいる", string translated = "Enemy on the right.")
    {
        App.Steps.EndRecognize(recognized);
        Relay();
        App.Steps.EndTranslate(translated);
        Relay();
        App.Steps.EndSynthesize(new SynthesizedClip(VolumeMatchRig.Phrase(0.25f, 24_000), 24_000));
        Relay();
        App.Advance(TimeSpan.FromSeconds(1));
        Relay();
    }

    public void MatchOneSentence()
    {
        OpenPanel();
        StartTest();
        Speak();
        Voice();
        Assert.True(Shows(Apply), Panel());
    }

    public string Text(string id) => Shows(id) ? page.TextOf(id) : "";

    public string Panel() => page.Evaluate<string>("document.getElementById('volume-match-panel').innerText");

    /// <summary>Shown, enabled and not covered where a pointer would press it.</summary>
    public bool Shows(string id) => page.Evaluate<bool>($$"""
        (() => {
          const element = document.getElementById({{JsonSerializer.Serialize(id)}});
          if (!element || element.disabled || !element.checkVisibility({ visibilityProperty: true })) return false;
          element.scrollIntoView({ block: 'nearest' });
          const box = element.getBoundingClientRect();
          const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
          return element === hit || element.contains(hit);
        })()
        """);

    /// <summary>How many places on the page show <paramref name="words"/> now.</summary>
    public int Showing(string words) => page.Evaluate<int>($$"""
        [...document.querySelectorAll('body *')].filter(element => element.checkVisibility()
          && [...element.childNodes].some(node => node.nodeType === Node.TEXT_NODE && node.textContent.includes({{JsonSerializer.Serialize(words)}}))).length
        """);

    public double Slider() => page.Evaluate<double>("Number(document.getElementById('slider-outgoing-voice-volume').value)");

    public string Focused() => page.Evaluate<string>("document.activeElement.id");

    private string[] Posted() => page.Evaluate<string[]>("window.standInPosted");
}
