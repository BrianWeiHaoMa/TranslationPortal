using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Audio's routine actions move no card: the test sound's and the copy's results show beside their buttons and a success
/// ends by itself, the microphone level row keeps its place before the first reading, and the test sound is offered only
/// while the chosen headphones are present (G33). Through the composed app and headless Edge.
/// </summary>
public sealed class AudioFeedbackPageTests
{
    private const int Lifetime = 4000;
    private const string TestFeedback = "headphone-test-feedback";
    private const string CopyFeedback = "copy-virtual-mic-feedback";
    private const string TestStarted = "Test sound started.";
    private const string NameCopied = "Name copied.";
    private const string NothingCopied = "Nothing was copied. Windows did not let TranslationPortal use the clipboard.";
    private static readonly TimeSpan ReadingPeriod = TimeSpan.FromMilliseconds(100);

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    public void The_three_cards_keep_their_places_through_every_routine_action(int width, int height, bool docked)
    {
        using var rig = new AppRig();
        var first = rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        var second = rig.Edge.AddMicrophone("second-mic", "Second microphone");
        rig.PageLoaded();
        if (docked)
        {
            Assert.True((bool)rig.PageAsks("translating", id: 900)["accepted"]!);
        }
        var script = new AudioScript(rig);
        script.Add(Click("nav-audio-devices"), InstallPageTimers());
        rig.PageSays(script.LastPost("microphone-chooser").ToJsonString());
        script.DeliverNew();
        script.Add(Inspect(new { record = "start", reading = "none" }));

        // The first level reading fills the reserved row.
        first.Sound = _ => -0.5f;
        rig.Advance(ReadingPeriod);
        script.DeliverNew();
        script.Add(Inspect(new { same = "start", reading = "shown" }));

        // A device choice: waiting, then its answer and the new microphone's view, then that microphone's first level.
        script.Add(ChooseOption("microphone-choice", second.Endpoint.Id), Inspect(new { same = "start" }));
        script.Answer(script.LastIntent("choose-microphone"));
        script.Add(Inspect(new { same = "start", reading = "none", toast = true }));
        second.Sound = _ => 0.25f;
        rig.Advance(ReadingPeriod);
        script.DeliverNew();
        script.Add(Inspect(new { same = "start", reading = "shown" }), AdvancePageTimers(Lifetime));

        // The test sound, accepted.
        script.Add(Click("headphone-test"), Inspect(new { same = "start", disabled = true }));
        script.Answer(script.LastIntent("play-headphone-test"));
        script.Add(
            Inspect(new { same = "start", slot = TestFeedback, button = "headphone-test", words = TestStarted }),
            AdvancePageTimers(Lifetime),
            Inspect(new { same = "start", slot = TestFeedback, words = "" }));

        // A copied name, accepted, then refused.
        script.Add(
            Click("copy-virtual-mic-name"),
            Inspect(new { same = "start", slot = CopyFeedback, button = "copy-virtual-mic-name", words = NameCopied }),
            AdvancePageTimers(Lifetime),
            Inspect(new { same = "start", slot = CopyFeedback, words = "" }),
            RefuseClipboard(),
            Click("copy-virtual-mic-name"),
            Inspect(new { same = "start", slot = CopyFeedback, button = "copy-virtual-mic-name", words = NothingCopied, error = true }));

        // The test sound refused: the headphones went missing after the click. Their missing state may change the card;
        // the refusal arriving beside the button moves nothing more.
        script.Add(Click("headphone-test"));
        var ask = script.LastIntent("play-headphone-test");
        headphones.Remove();
        rig.Settle();
        script.DeliverNew();
        var at = rig.Sent.Count;
        rig.PageSays(ask.ToJsonString());
        script.Add(Inspect(new { record = "missing" }));
        script.DeliverNew();
        script.Add(Inspect(new
        {
            same = "missing",
            slot = TestFeedback,
            button = "headphone-test",
            words = $"The test sound could not play. Connect {headphones.Endpoint.Name}, or choose other headphones.",
            error = true,
        }));
        Assert.Contains(rig.Sent.Skip(at), message => (string?)JsonNode.Parse(message)!["type"] == WindowMessages.AnswerType);

        var page = RunAtCssViewport(width, height, script.Steps, AudioInspection);
        Assert.True(page.IsShown("audio-devices-view"));
        Assert.Equal(docked, page.IsShown("live-transcript-dock"));
        Assert.False(page.Has("device-feedback"));
    }

    [Fact]
    public void A_success_ends_by_itself_and_a_refusal_stays_until_the_next_try_replaces_it()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        var script = new AudioScript(rig);
        script.Add(Click("nav-audio-devices"), InstallPageTimers(), Click("headphone-test"));
        var ask = script.LastIntent("play-headphone-test");
        headphones.Remove();
        rig.PageSays(ask.ToJsonString());
        script.DeliverNew();
        var refusal = $"The test sound could not play. Connect {headphones.Endpoint.Name}, or choose other headphones.";
        script.Add(
            Inspect(new { slot = TestFeedback, words = refusal, error = true, disabled = true }),
            AdvancePageTimers(Lifetime * 3),
            Inspect(new { slot = TestFeedback, words = refusal, error = true }));
        headphones.Return();
        rig.Settle();
        script.DeliverNew();
        script.Add(Inspect(new { slot = TestFeedback, words = refusal, error = true, disabled = false }), Click("headphone-test"));
        script.Add(Inspect(new { slot = TestFeedback, words = "" }));
        script.Answer(script.LastIntent("play-headphone-test"));
        script.Add(
            Inspect(new { slot = TestFeedback, words = TestStarted }),
            AdvancePageTimers(Lifetime - 1),
            Inspect(new { slot = TestFeedback, words = TestStarted }),
            AdvancePageTimers(1),
            Inspect(new { slot = TestFeedback, words = "" }),
            RefuseClipboard(),
            Click("copy-virtual-mic-name"),
            AdvancePageTimers(Lifetime * 3),
            Inspect(new { slot = CopyFeedback, words = NothingCopied, error = true }));

        var page = RunAtCssViewport(1280, 800, script.Steps, AudioInspection);
        Assert.Empty(page.Clipboard);
    }

    [Fact]
    public void The_test_sound_is_offered_only_while_the_chosen_headphones_are_present()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        var script = new AudioScript(rig);
        script.Add(Click("nav-audio-devices"), Inspect(new { disabled = true }));

        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice("gone", "Old headphones")).IsSaved);
        rig.Settle();
        script.DeliverNew();
        script.Add(Inspect(new { disabled = true }));

        var headphones = rig.Edge.AddHeadphones("gone", "Old headphones", StandInAudioEdge.Mono48k);
        rig.Settle();
        script.DeliverNew();
        script.Add(Inspect(new { disabled = false }), Click("headphone-test"), Inspect(new { disabled = true }));
        script.Answer(script.LastIntent("play-headphone-test"));
        script.Add(Inspect(new { disabled = false }));

        headphones.Remove();
        rig.Settle();
        script.DeliverNew();
        script.Add(Inspect(new { disabled = true }), Click("headphone-test"));

        var page = RunAtCssViewport(1280, 800, script.Steps, AudioInspection);
        Assert.Single(page.Posted, post => post.Contains("play-headphone-test", StringComparison.Ordinal));
    }

    [Fact]
    public void With_no_microphone_the_reserved_level_row_shows_no_reading_and_keeps_the_cards_height()
    {
        using var absent = new AppRig();
        absent.PageLoaded();
        var none = new AudioScript(absent);
        none.Add(Click("nav-audio-devices"));
        absent.PageSays(none.LastPost("microphone-chooser").ToJsonString());
        none.DeliverNew();
        none.Add(Inspect(new { reading = "none" }), ReadStyle("#microphone-device", "height"));

        using var present = new AppRig();
        var microphone = present.MakeEverythingPresent();
        present.PageLoaded();
        var reading = new AudioScript(present);
        reading.Add(Click("nav-audio-devices"));
        present.PageSays(reading.LastPost("microphone-chooser").ToJsonString());
        microphone.Sound = _ => 0.5f;
        present.Advance(ReadingPeriod);
        reading.DeliverNew();
        reading.Add(Inspect(new { reading = "shown" }), ReadStyle("#microphone-device", "height"));

        var withoutMicrophone = RunAtCssViewport(1280, 800, none.Steps, AudioInspection);
        var withReading = RunAtCssViewport(1280, 800, reading.Steps, AudioInspection);
        Assert.Contains("No microphones found", withoutMicrophone.TextOf("microphone-choice"), StringComparison.Ordinal);
        Assert.Equal(withReading.Styles["#microphone-device height"], withoutMicrophone.Styles["#microphone-device height"]);
    }

    // The page's steps so far, extended with each host message as the composed app sends it.
    private sealed class AudioScript
    {
        private readonly AppRig rig;
        private readonly List<PageStep> steps;
        private int delivered;

        public AudioScript(AppRig rig)
        {
            this.rig = rig;
            rig.Settle();
            steps = [.. rig.Sent.Select(Deliver)];
            delivered = rig.Sent.Count;
        }

        public PageStep[] Steps => [.. steps];

        public void Add(params PageStep[] more) => steps.AddRange(more);

        public void DeliverNew()
        {
            steps.AddRange(rig.Sent.Skip(delivered).Select(Deliver));
            delivered = rig.Sent.Count;
        }

        public JsonObject LastPost(string type) => RunAtCssViewport(1280, 800, Steps, AudioInspection).Posted
            .Select(post => JsonNode.Parse(post)!.AsObject())
            .Last(post => (string?)post["type"] == type);

        public JsonObject LastIntent(string name)
        {
            var intent = LastPost(WindowMessages.IntentType);
            Assert.Equal(name, (string?)intent["name"]);
            return intent;
        }

        public void Answer(JsonObject intent)
        {
            rig.PageSays(intent.ToJsonString());
            rig.Settle();
            DeliverNew();
        }
    }

    private const string AudioInspection = """
        window.audioLayouts = {};
        function audioCards() {
          const cards = [...document.querySelectorAll('#audio-devices-view .device-card')];
          if (cards.length !== 3 || cards.some((card) => !isRenderedVisible(card))) throw new Error('The three Audio cards are not all shown');
          return cards.map((card) => {
            const box = card.getBoundingClientRect();
            return [box.left, box.top, box.width, box.height];
          });
        }
        function inspectPage({ record, same, reading, slot, button, words, error, disabled, toast }) {
          if (record) window.audioLayouts[record] = audioCards();
          if (same) {
            const before = window.audioLayouts[same];
            const now = audioCards();
            now.forEach((box, card) => {
              if (box.some((number, at) => Math.abs(number - before[card][at]) > 0.5)) {
                throw new Error('Audio card ' + card + ' moved from ' + JSON.stringify(before[card]) + ' to ' + JSON.stringify(box) + ' at ' + innerWidth + 'x' + innerHeight);
              }
            });
          }
          if (reading) {
            const row = document.getElementById('chooser-microphone-reading');
            const meter = document.getElementById('chooser-microphone-level');
            const seen = getComputedStyle(meter).visibility === 'visible' && !row.closest('[hidden]') && meter.getClientRects().length > 0;
            if (reading === 'none' && (seen || meter.value !== 0)) throw new Error('The level row shows a reading before the microphone sent one: ' + meter.value);
            if (reading === 'shown' && (!seen || meter.value <= 0)) throw new Error('The level row shows no reading after the first level');
          }
          if (slot) {
            const feedback = document.getElementById(slot);
            if (feedback.textContent !== words) throw new Error('#' + slot + ' says "' + feedback.textContent + '", expected "' + words + '"');
            if (words) {
              const color = getComputedStyle(feedback).color;
              const probe = document.createElement('span');
              probe.style.color = 'var(--green)';
              feedback.parentElement.append(probe);
              const green = getComputedStyle(probe).color;
              probe.remove();
              if (error && (!feedback.classList.contains('is-error') || color === green)) throw new Error('#' + slot + ' refusal is not red: ' + color);
              if (!error && (feedback.classList.contains('is-error') || color !== green)) throw new Error('#' + slot + ' success is not green: ' + color);
              if (!isRenderedVisible(feedback)) throw new Error('#' + slot + ' is not shown');
              if (feedback.scrollHeight > feedback.clientHeight + 1) throw new Error('#' + slot + ' cuts its words at ' + innerWidth + 'x' + innerHeight);
            }
            if (button) {
              const own = document.getElementById(button).getBoundingClientRect();
              const box = feedback.getBoundingClientRect();
              if (box.left < own.right || box.top > own.bottom || box.bottom < own.top) throw new Error('#' + slot + ' is not beside #' + button);
            }
          }
          if (disabled !== undefined && document.getElementById('headphone-test').disabled !== disabled) {
            throw new Error('Play test sound should be ' + (disabled ? 'disabled' : 'enabled'));
          }
          if (toast && document.querySelectorAll('#toasts .toast').length !== 1) throw new Error('The device choice did not confirm in a toast');
        }
        """;
}
