using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Finished outcomes said once in one hidden polite region, a line each: every terminal outcome as it happens, outcomes
/// finishing together each read, nothing for the stages on the way or a revision of an outcome already said, and nothing
/// for what a recovered page is sent again unless it finishes afterwards (G17, G18, G19, G29).
/// </summary>
public sealed class TranscriptAnnouncementPageTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static string Outgoing(int number, int revision, string? recognized, string? translated, UtteranceOutcome? outcome,
        bool replayed = false, bool isTest = false, StepFailure? failure = null, Language? translatedLanguage = null) =>
        WindowMessages.Entry(new(number, revision, Direction.Outgoing, recognized, translated, outcome, failure,
            translated != null && outcome != UtteranceOutcome.NotVoiced ? TimeSpan.FromMilliseconds(900) : null, IsTest: isTest,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: translatedLanguage ?? Language.English), replayed);

    private static string Incoming(int number, string recognized, string? translated, UtteranceOutcome outcome, bool replayed = false) =>
        WindowMessages.Entry(new(number, 2, Direction.Incoming, recognized, translated, outcome, null, null,
            RecognizedLanguage: Language.English, TranslatedLanguage: Language.Japanese), replayed);

    private static PageStep Says(string? words, string? lang = null) => Inspect(new { says = words == null ? Array.Empty<string>() : [words], lang });

    private static PageStep SaysEach(params string[] words) => Inspect(new { says = words, lang = (string?)null });

    [Fact]
    public void Each_live_outcome_is_said_once_and_stages_revisions_and_replayed_outcomes_are_not()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var failure = new StepFailure(FailureCause.ProviderUnreachable, "The provider could not be reached.");
        var sameLanguage = WindowMessages.Entry(new(8, 2, Direction.Outgoing, "Hold the door", null, UtteranceOutcome.Voiced, null,
            TimeSpan.FromMilliseconds(400), RecognizedLanguage: Language.English, TranslatedLanguage: Language.English));
        RunAtCssViewport(1280, 800,
            [
                .. app.Sent.Select(Deliver),
                Says(null),
                Deliver(Outgoing(1, 1, null, null, null)),
                Deliver(Outgoing(1, 2, "右に敵", null, null)),
                Deliver(Outgoing(1, 3, "右に敵", "Enemy on the right", null)),
                Says(null),
                Deliver(Outgoing(1, 4, "右に敵", "Enemy on the right", UtteranceOutcome.Voiced)),
                Says("Outgoing voiced: Enemy on the right", "en"),
                Deliver(Outgoing(1, 4, "右に敵", "Enemy on the right", UtteranceOutcome.Voiced)),
                Deliver(Outgoing(1, 5, "右に敵", "Enemy on the right", UtteranceOutcome.Voiced)),
                Says(null),
                Deliver(Incoming(2, "Nice, let's push", "いいね、行こう", UtteranceOutcome.Voiced)),
                Says("Incoming voiced: いいね、行こう", "ja"),
                Deliver(Incoming(3, "Where did Wraith go?", null, UtteranceOutcome.Heard)),
                Says("Incoming heard: Where did Wraith go?"),
                Deliver(Outgoing(4, 2, "待って", "Wait", UtteranceOutcome.CutShort)),
                Says("Outgoing cut short: Wait"),
                // A cancel discards several waiting utterances at once: each is read.
                Deliver(Outgoing(5, 2, "まだ", "Not yet", UtteranceOutcome.NotVoiced)),
                Deliver(Outgoing(14, 2, "まだまだ", null, UtteranceOutcome.NotVoiced)),
                Deliver(Outgoing(15, 1, null, null, UtteranceOutcome.NotVoiced)),
                SaysEach("Outgoing not voiced", "Outgoing not voiced", "Outgoing not voiced"),
                Deliver(Outgoing(6, 2, "左", null, UtteranceOutcome.Failed, failure: failure)),
                Says("Outgoing failed: The provider could not be reached."),
                Deliver(Outgoing(7, 2, "テスト", "Testing", UtteranceOutcome.Voiced, isTest: true)),
                Says("Outgoing test voiced: Testing"),
                Deliver(sameLanguage),
                Says("Outgoing voiced: Hold the door"),
                Deliver(Outgoing(9, 2, "了解", "Got it", UtteranceOutcome.Voiced)),
                Says("Outgoing voiced: Got it"),
                Deliver(Outgoing(10, 2, "了解", "Got it", UtteranceOutcome.Voiced)),
                Says("Outgoing voiced: Got it"),
                Deliver(Outgoing(11, 2, "了解", "Got it", UtteranceOutcome.Voiced)),
                Says("Outgoing voiced: Got it"),
                // What a recovered page is sent again: outcomes already final stay unsaid, one finishing afterwards is said.
                Deliver(Outgoing(12, 2, "一つ目", "The first", UtteranceOutcome.Voiced, replayed: true)),
                Deliver(Outgoing(13, 2, "二つ目", "The second", null, replayed: true)),
                Deliver(Outgoing(1, 5, "右に敵", "Enemy on the right", UtteranceOutcome.Voiced, replayed: true)),
                Says(null),
                Deliver(Outgoing(13, 3, "二つ目", "The second", UtteranceOutcome.Voiced)),
                Says("Outgoing voiced: The second"),
            ], Inspection);
    }

    [Fact]
    public void A_recovered_page_says_only_what_finishes_after_it_loads()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        rig.Hold();
        rig.Steps.EndRecognize("一つ目");
        rig.Steps.EndTranslate("The first");
        rig.Acknowledge(1);
        rig.Steps.EndSynthesize();
        rig.Advance(Second);
        rig.Hold();
        rig.Steps.EndRecognize("二つ目");
        rig.Steps.EndTranslate("The second");
        rig.Steps.EndSynthesize();
        rig.PageFails();
        var sentBeforeLoad = rig.Sent.Count;
        rig.PageLoaded();

        var replay = rig.Sent.Skip(sentBeforeLoad).Select(text => JsonNode.Parse(text)!)
            .Where(message => (string?)message["type"] == WindowMessages.EntryType).ToList();
        Assert.Equal([1, 2], replay.Select(entry => (int)entry["number"]!));
        Assert.All(replay, entry => Assert.True((bool)entry["replayed"]!));
        Assert.Equal("voiced", (string?)replay[0]["outcome"]);
        Assert.Null(replay[1]["outcome"]);

        var loaded = Run(rig.Sent.Skip(sentBeforeLoad).Select(Deliver).ToArray());
        var acknowledgment = loaded.Posted.Single(text => text.Contains("\"acknowledged\"", StringComparison.Ordinal) && text.Contains("\"number\":2", StringComparison.Ordinal));
        var finishedFrom = rig.Sent.Count;
        rig.PageSays(acknowledgment);
        rig.Advance(2 * Second);
        var finished = rig.Sent.Skip(finishedFrom).Select(text => JsonNode.Parse(text)!)
            .Where(message => (string?)message["type"] == WindowMessages.EntryType).ToList();
        Assert.Contains(finished, entry => (string?)entry["outcome"] == "voiced" && (int)entry["number"]! == 2 && !(bool)entry["replayed"]!);

        RunAtCssViewport(1280, 800,
            [
                .. rig.Sent.Skip(sentBeforeLoad).Take(finishedFrom - sentBeforeLoad).Select(Deliver),
                Says(null),
                .. rig.Sent.Skip(finishedFrom).Select(Deliver),
                Says("Outgoing voiced: The second"),
            ], Inspection);
    }

    // Each check reads the region against the one before it: what was said since is the lines added after the last line
    // seen, which a polite region reads one by one, the same words twice included.
    private const string Inspection = """
        let previousLast = null;
        function inspectPage({ says, lang }) {
          const fail = (message) => { throw new Error(message); };
          const region = document.getElementById('transcript-announcer');
          if (region.getAttribute('aria-live') !== 'polite' || region.getAttribute('aria-atomic') === 'true') fail('The region is not polite, one line at a time');
          if (region.closest('[aria-hidden="true"], [inert]')) fail('The region is hidden from assistive technology');
          if (document.querySelector('#transcript[aria-live], #transcript [aria-live]') || document.getElementById('transcript').closest('[aria-live]')) {
            fail('The transcript list is a live region');
          }
          const rect = region.getBoundingClientRect();
          if (rect.width > 1 || rect.height > 1) fail('The region is visible: ' + JSON.stringify(rect));
          const lines = [...region.children];
          const start = previousLast ? lines.indexOf(previousLast) + 1 : 0;
          if (previousLast && start === 0) fail('A line not yet read was removed');
          const added = lines.slice(start);
          if (JSON.stringify(added.map((line) => line.textContent)) !== JSON.stringify(says)) {
            fail('Said ' + JSON.stringify(added.map((line) => line.textContent)) + ', expected ' + JSON.stringify(says));
          }
          if (lang && added.at(-1).querySelector('span')?.lang !== lang) fail('The words are not marked ' + lang);
          if (added.length) previousLast = added.at(-1);
        }
        """;
}
