using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Each provider's key stays with its provider in Engines (G3): a key typed for one and not saved is in no other
/// provider's detail and in no intent sent while another is shown, *Check and save key* sends the key with the engine
/// whose detail shows it, a refusal is said only in its provider's detail, and a stored key shows only its own last four.
/// The host's messages leave a half-typed key, the focus, an open removal question, the chosen row and the scroll place
/// as they were (Composition, Window: the whole view state on every change).
/// </summary>
public sealed class EnginesListKeysPageTests
{
    private const string Typed = "synthetic-cirrus-key-only-for-tests-HALF";
    private const string Saved = "synthetic-dovetail-key-only-for-tests-9Z9Z";

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void A_key_typed_for_one_provider_reaches_no_other_and_each_answer_stays_in_its_own_detail(int width, int height)
    {
        var steps = FiveEngines(out _);
        var seen = OperateAtCssViewport(width, height, steps, "", page =>
        {
            page.ClickId("cirrus-engine-row");
            page.ClickId("cirrus-key");
            page.TypeText(Typed);
            page.ClickId("dovetail-engine-row");
            var fields = FieldValues(page);
            page.ClickId("dovetail-key");
            page.TypeText(Saved);
            page.KeyWithText("Enter", 13, "\r");
            var intents = page.Intents();
            var id = (long)JsonNode.Parse(intents.Last())!["id"]!;
            page.Deliver(WindowMessages.Answer(id, new IntentAnswer(false, "Dovetail rejected this key, so it was not saved.")));
            return (fields, intents,
                Notices: page.Evaluate<Dictionary<string, string>>(
                    "Object.fromEntries([...document.querySelectorAll('.engine-card [id$=\"-key-feedback\"]')].map((notice) => [notice.id, notice.hidden ? '' : notice.textContent]))"),
                Masks: page.Evaluate<Dictionary<string, string>>(
                    "Object.fromEntries([...document.querySelectorAll('.engine-card [id$=\"-key-mask\"]')].map((mask) => [mask.id, mask.textContent]))"));
        });

        // Leaving Cirrus's detail let its entry go; no other provider's field ever held it.
        Assert.All(seen.fields.Values, value => Assert.Equal("", value));
        var intent = JsonNode.Parse(Assert.Single(seen.intents))!;
        Assert.Equal("enter-cloud-key", (string?)intent["name"]);
        Assert.Equal("dovetail", (string?)intent["arguments"]!["engine"]);
        Assert.Equal(Saved, (string?)intent["arguments"]!["key"]);
        Assert.DoesNotContain(seen.intents, text => text.Contains("HALF", StringComparison.Ordinal));
        Assert.Contains("Dovetail rejected", seen.Notices["dovetail-key-feedback"], StringComparison.Ordinal);
        Assert.All(seen.Notices.Where(notice => notice.Key != "dovetail-key-feedback"), notice => Assert.Equal("", notice.Value));
        Assert.Equal("AU12", seen.Masks["aurora-key-mask"]);
        Assert.Equal("BW34", seen.Masks["brightwave-key-mask"]);
        Assert.Equal("", seen.Masks["cirrus-key-mask"]);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Messages_from_the_host_leave_a_half_typed_key_an_open_question_and_the_scroll_place_as_they_were(int width, int height)
    {
        var steps = FiveEngines(out var later);
        var (typing, asking) = OperateAtCssViewport(width, height, steps, "", page =>
        {
            page.ClickId("cirrus-engine-row");
            page.ClickId("cirrus-key");
            page.TypeText(Typed[..20]);
            page.Evaluate<bool>("(document.getElementById('cirrus-key').setSelectionRange(7, 7), true)");
            var before = Place(page, "cirrus-key");
            foreach (var message in later)
            {
                page.Deliver(message);
            }

            var typingAfter = (before, after: Place(page, "cirrus-key"));

            page.ClickId("aurora-engine-row");
            page.ClickId("remove-aurora-key");
            var asked = Place(page, "aurora-remove-confirm");
            foreach (var message in later)
            {
                page.Deliver(message);
            }

            return (typingAfter, (asked, after: Place(page, "aurora-remove-confirm")));
        });

        Assert.Equal(typing.before, typing.after);
        Assert.Contains("cirrus-key|" + Typed[..20] + "|7|", typing.after, StringComparison.Ordinal);
        Assert.Equal(asking.asked, asking.after);
        Assert.Contains("keep-aurora-key|", asking.after, StringComparison.Ordinal);
        Assert.Contains("|open|", asking.after, StringComparison.Ordinal);
    }

    [Fact]
    public void Replace_opened_while_the_removal_question_stands_ends_the_question()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-RPLC"));
        rig.Settle();
        var page = Run([.. rig.Sent.Select(Deliver), Click("nav-engines"), Click("gemini-engine-row"), Click("remove-gemini-key"), Click("replace-gemini-key")]);
        Assert.True(page.IsHidden("gemini-remove-confirm"));
        Assert.False(page.IsHidden("gemini-key-form"));
        Assert.Equal("gemini-key", page.FocusedId);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void With_five_engines_primary_belongs_only_to_the_selected_unready_engine_and_moves_with_selection(int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.Local.SetReady(false);
        rig.PageLoaded();
        rig.Settle();
        var catalogue = StandInEngineCatalogue.Messages(rig.Sent).Select(Deliver).ToArray();
        var baseView = JsonNode.Parse(StandInEngineCatalogue.WithCatalogue(rig.View.ToJsonString()))!.AsObject();
        string ViewFor(string name, string label, bool isLocal, bool ready)
        {
            var copy = baseView.DeepClone().AsObject();
            copy["engine"]!["name"] = name;
            copy["engine"]!["label"] = label;
            copy["engine"]!["isLocal"] = isLocal;
            copy["engine"]!["ready"] = ready;
            copy["engine"]!["savedName"] = name;
            return copy.ToJsonString();
        }

        var localNotDownloaded = WindowMessages.LocalModels(new LocalModelsState(false, false, 3_000_000, null, null), removing: false);
        OperateAtCssViewport(width, height, [.. catalogue, Deliver(localNotDownloaded), Click("nav-engines")], "", page =>
        {
            string[] Primaries() => page.Evaluate<string[]>(
                "[...document.querySelectorAll('#engines-view button.btn-primary')].map(b => b.id).sort()");

            // Local selected and unready -> only download-local-models is primary across all five engines.
            Assert.Equal(["download-local-models"], Primaries());
            foreach (var row in new[] { "aurora-engine-row", "brightwave-engine-row", "cirrus-engine-row", "dovetail-engine-row" })
            {
                page.ClickId(row);
                Assert.Equal(["download-local-models"], Primaries());
            }

            // Selecting ready Aurora demotes Local and every unready provider (Cirrus, Dovetail).
            page.ClickId("aurora-engine-row");
            page.ClickId("select-aurora");
            var auroraIntent = JsonNode.Parse(page.Intents().Last())!;
            Assert.Equal("aurora", (string?)auroraIntent["arguments"]!["engine"]);
            page.Deliver(WindowMessages.Answer((long)auroraIntent["id"]!, new IntentAnswer(true, "Aurora selected.")));
            page.Deliver(ViewFor("aurora", "Aurora", false, true));
            Assert.Empty(Primaries());

            // Switching to unready Cirrus makes save-cirrus-key the sole primary; Dovetail and Local stay plain.
            page.Deliver(ViewFor("cirrus", "Cirrus", false, false));
            Assert.Equal(["save-cirrus-key"], Primaries());

            // Selecting ready unchecked Brightwave posts choose-engine and clears all readying primaries.
            page.ClickId("brightwave-engine-row");
            page.ClickId("select-brightwave");
            var brightwaveIntent = JsonNode.Parse(page.Intents().Last())!;
            Assert.Equal("brightwave", (string?)brightwaveIntent["arguments"]!["engine"]);
            page.Deliver(WindowMessages.Answer((long)brightwaveIntent["id"]!, new IntentAnswer(true, "Brightwave selected.")));
            page.Deliver(ViewFor("brightwave", "Brightwave", false, true));
            Assert.Empty(Primaries());
            return true;
        });
    }

    // Every provider's key field's value, by id.
    private static Dictionary<string, string> FieldValues(PointerSession page) => page.Evaluate<Dictionary<string, string>>(
        "Object.fromEntries([...document.querySelectorAll('.cloud-key-form input')].map((input) => [input.id, input.value]))");

    // What a message must not move: the focus with its value and caret, the open question, the chosen row, the view's
    // scroll place, and where `id` stands.
    private static string Place(PointerSession page, string id) => page.Evaluate<string>("""
        ((id) => {
          const focused = document.activeElement;
          const box = document.getElementById(id).getBoundingClientRect();
          const question = [...document.querySelectorAll('.engine-confirm')].some((item) => !item.hidden) ? 'open' : 'closed';
          return [focused?.id, focused?.value ?? '', focused?.selectionStart ?? '', question,
            document.querySelector('.engine-row[aria-current="true"]')?.id, document.querySelector('#engines-view > .page').scrollTop,
            Math.round(box.top), Math.round(box.left)].join('|');
        })
        """ + "(" + JsonSerializer.Serialize(id) + ")");

    // The five engines in Engines, and the messages that follow: a mode switch, a transcript entry, a download's progress.
    private static PageStep[] FiveEngines(out string[] later)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();
        // An entry already shown, so the transcript's dock stands from the start and the later messages are the view's alone.
        PageStep[] steps = [.. StandInEngineCatalogue.Messages(rig.Sent).Select(Deliver), Deliver(Failed(1)), Click("nav-engines")];
        var sentBefore = rig.Sent.Count;
        // Pass-through, which docks no transcript: the switch itself moves nothing in Engines.
        Assert.True((bool)rig.PageAsks("pass-through")["accepted"]!);
        rig.Settle();
        var switched = rig.Sent.Skip(sentBefore).Where(text => (string?)JsonNode.Parse(text)!["type"] == WindowMessages.ViewType).Last();
        later =
        [
            StandInEngineCatalogue.WithCatalogue(switched),
            Failed(2),
            WindowMessages.LocalModels(new LocalModelsState(false, true, 3_000_000, 1_000_000, null), removing: false),
        ];
        return steps;
    }

    private static string Failed(int number) => WindowMessages.Entry(new TranscriptEntry(number, 1, Direction.Outgoing, "こんにちは", null,
        UtteranceOutcome.Failed, new StepFailure(FailureCause.ProviderUnreachable, "The step failed."), Engine: EngineName.Local));
}
