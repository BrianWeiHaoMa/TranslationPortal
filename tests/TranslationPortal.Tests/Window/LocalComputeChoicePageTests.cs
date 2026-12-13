using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Engines' Local detail on this PC's processing (G2): `Recognition and translation on this PC` saved as Automatic or
/// Processor only through the composed app, `Last model load` told apart from that preference, and `Try card on next
/// load` offered exactly as the host's policy says; operated with real pointer and keys, and fitting the window.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class LocalComputeChoicePageTests
{
    private const string Chosen = "#local-processing-choices [aria-checked=\"true\"]";

    private static readonly PageStep[] OpenLocalDetail = [Click("nav-engines"), Click("local-engine-row")];

    // The composed app over both stand-in sets, High quality's files downloaded when `downloaded`.
    private static AppRig App(ScratchFolder storage, bool downloaded, StandInGraphics? graphics = null)
    {
        var source = TwoSetSource();
        return new AppRig(storage: storage, graphics: graphics ?? StandInGraphics.Nvidia(16_376), openLocalModels: path =>
        {
            if (downloaded)
            {
                Place(source, path, FilesOf(source, HighQualityModel));
            }

            return OpenTwoSets(path, source);
        });
    }

    // The latest `local-models` state with its processing policy as given.
    private static string WithCompute(JsonObject models, string preference, string? lastLoad, bool canRetryCard = false, bool retryArmed = false,
        bool reloadPending = false)
    {
        var state = models.DeepClone().AsObject();
        state["runningOn"] = lastLoad;
        state["compute"] = new JsonObject
        {
            ["preference"] = preference,
            ["lastLoad"] = lastLoad,
            ["canRetryCard"] = canRetryCard,
            ["retryArmed"] = retryArmed,
            ["reloadPending"] = reloadPending,
        };
        return state.ToJsonString();
    }

    private static string Answer(string intent, bool accepted, string? reason = null) =>
        JsonSerializer.Serialize(new { type = "answer", id = (long)JsonNode.Parse(intent)!["id"]!, accepted, reason });

    // Hands the page's intents posted since `relayed` to the composed app, and the app's messages since then to the page.
    private static int Relay(PointerSession page, AppRig app, int relayed)
    {
        var intents = page.Intents();
        var sentAt = app.Sent.Count;
        foreach (var intent in intents.Skip(relayed))
        {
            app.PageSays(intent);
        }

        app.Settle();
        foreach (var message in app.Sent.Skip(sentAt))
        {
            page.Deliver(message);
        }

        return intents.Length;
    }

    private static string Checked(PointerSession page) => page.Evaluate<string>("document.querySelector('" + Chosen + "').id");

    private static string Focused(PointerSession page) => page.Evaluate<string>("document.activeElement.id");

    private static bool Shown(PointerSession page, string id) =>
        page.Evaluate<bool>("(() => { const e = document.getElementById('" + id + "'); return Boolean(e) && e.getClientRects().length > 0; })()");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Automatic_or_processor_only_is_saved_for_this_pc_by_pointer_and_key_and_a_refused_save_returns_the_radio(bool downloaded)
    {
        using var storage = new ScratchFolder();
        using var app = App(storage, downloaded);
        app.PageLoaded();
        var startup = Path.Combine(storage.Path, "startup.json");

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), .. OpenLocalDetail], "", page =>
        {
            var start = (Checked: Checked(page), Hint: page.TextOf("local-processing-hint"), Label: page.TextOf("local-processing-label"));
            // The saved choice asks nothing; the other one is saved through the host.
            page.ClickId("local-processing-automatic");
            var clickedSaved = page.Intents().Length;
            page.ClickId("local-processing-processor-only");
            var saved = page.Intents()[^1];
            var beforeAnswer = Checked(page);
            var relayed = Relay(page, app, 0);
            var afterSave = (Checked: Checked(page), Note: Shown(page, "local-processing-note"), File: File.ReadAllText(startup));
            // Back to Automatic by key while the startup file cannot be replaced: refused, the radio returns.
            string refusedIntent;
            string whileRefusing;
            using (new FileStream(startup, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                page.Key("ArrowLeft", 0x25);
                refusedIntent = page.Intents()[^1];
                whileRefusing = Checked(page);
                relayed = Relay(page, app, relayed);
            }

            var refused = (Checked: Checked(page), Focused: Focused(page), Note: page.TextOf("local-processing-note"));
            // Arrowed again with the file free: saved.
            page.Key("ArrowRight", 0x27);
            page.Key("ArrowLeft", 0x25);
            Relay(page, app, relayed);
            return (Start: start, ClickedSaved: clickedSaved, Saved: saved, BeforeAnswer: beforeAnswer, WhileRefusing: whileRefusing, AfterSave: afterSave,
                RefusedIntent: refusedIntent, Refused: refused,
                End: (Checked: Checked(page), Focused: Focused(page), Note: Shown(page, "local-processing-note")));
        });

        Assert.Equal("local-processing-automatic", seen.Start.Checked);
        Assert.Equal("Recognition and translation on this PC", seen.Start.Label);
        Assert.Equal("Voice always uses the processor. A change applies when the local models next load, never during speech.", seen.Start.Hint);
        Assert.Equal(0, seen.ClickedSaved);
        var saved = JsonNode.Parse(seen.Saved)!;
        Assert.Equal("set-local-processing", (string?)saved["name"]);
        Assert.Equal("""{"processing":"processor-only"}""", saved["arguments"]!.ToJsonString());
        // A choice shows as made only once the host says it was saved (State Settings: "appears in the window only after the move succeeds").
        Assert.Equal("local-processing-automatic", seen.BeforeAnswer);
        Assert.Equal("local-processing-processor-only", seen.WhileRefusing);
        Assert.Equal(("local-processing-processor-only", false, """{"localProcessorOnly":true}"""), seen.AfterSave);
        Assert.Equal("""{"processing":"automatic"}""", JsonNode.Parse(seen.RefusedIntent)!["arguments"]!.ToJsonString());
        Assert.Equal(("local-processing-processor-only", "local-processing-processor-only", "The processing choice could not be saved on this PC. Nothing changed."),
            seen.Refused);
        Assert.Equal(("local-processing-automatic", "local-processing-automatic", false), seen.End);
        Assert.False(File.Exists(startup));
        Assert.Equal("automatic", (string?)Latest(app)["compute"]!["preference"]);

        // After the page's process fails, the replayed state shows the saved choice.
        Assert.True(Ask(app, LocalModelIntents.ProcessingName, 900, """{"processing":"processor-only"}"""));
        app.PageFails();
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        var reloaded = Run([.. app.Sent.Skip(reloadAt).Select(Deliver), .. OpenLocalDetail]);
        Assert.Contains("aria-checked=\"true\"", Regex.Match(reloaded.Dom, "<\\w+[^>]*\\bid=\"local-processing-processor-only\"[^>]*>").Value,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Last_model_load_says_where_the_last_load_ran_apart_from_the_saved_preference_until_the_next_load()
    {
        using var storage = new ScratchFolder();
        using var app = App(storage, downloaded: true);
        app.PageLoaded();
        var models = Latest(app);

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), .. OpenLocalDetail], "", page =>
        {
            (string Checked, string Load, bool Pending, string Chip) Look()
            {
                return (Checked(page), Shown(page, "local-last-load-field") ? page.TextOf("local-last-load") : "",
                    Shown(page, "local-processing-pending"), page.TextOf("engine-chip"));
            }

            var unloaded = Look();
            // Processor only saved while the models loaded on the card still serve: the radio says the preference, the
            // last load what served, and the change waits for the next load.
            page.Deliver(WithCompute(models, "processor-only", "graphics-card", reloadPending: true));
            var waiting = Look();
            var pendingWords = page.TextOf("local-processing-pending");
            page.Deliver(WithCompute(models, "processor-only", "processor-chosen"));
            var loaded = Look();
            page.Deliver(WithCompute(models, "automatic", "processor-card-failed", canRetryCard: true));
            var failed = Look();
            page.Deliver(WithCompute(models, "automatic", "processor-no-card"));
            var noCard = Look();
            page.Deliver(WithCompute(models, "automatic", "graphics-card"));
            var card = Look();
            page.ClickId("local-model-set-standard");
            var otherShown = Look();
            return (OtherShown: otherShown, Unloaded: unloaded, Waiting: waiting, PendingWords: pendingWords, Loaded: loaded, Failed: failed, NoCard: noCard, Card: card);
        });

        Assert.Equal(("local-processing-automatic", "", false), (seen.Unloaded.Checked, seen.Unloaded.Load, seen.Unloaded.Pending));
        Assert.Equal(("local-processing-processor-only", "Graphics card", true), (seen.Waiting.Checked, seen.Waiting.Load, seen.Waiting.Pending));
        Assert.Equal("Saved. Applies when the local models next load.", seen.PendingWords);
        Assert.Equal(("local-processing-processor-only", "Processor · your choice", false), (seen.Loaded.Checked, seen.Loaded.Load, seen.Loaded.Pending));
        Assert.Equal(("local-processing-automatic", "Processor · the graphics card could not be used", false),
            (seen.Failed.Checked, seen.Failed.Load, seen.Failed.Pending));
        Assert.Equal("Processor · no supported graphics card", seen.NoCard.Load);
        Assert.Equal("Graphics card", seen.Card.Load);
        // Per PC, not per set: inspecting the set not downloaded still says where the set in use last loaded.
        Assert.Equal(("local-processing-automatic", "Graphics card"), (seen.OtherShown.Checked, seen.OtherShown.Load));
        foreach (var look in new[] { seen.Waiting, seen.Loaded, seen.Failed, seen.NoCard, seen.Card })
        {
            Assert.DoesNotMatch("Processor|Graphics card", look.Chip);
        }
    }

    [Fact]
    public void Try_card_on_next_load_is_offered_exactly_as_the_hosts_policy_says_and_asked_once_by_pointer_or_key()
    {
        using var storage = new ScratchFolder();
        using var app = App(storage, downloaded: true);
        app.PageLoaded();
        var models = Latest(app);
        var armed = WithCompute(models, "automatic", "processor-chosen", retryArmed: true, reloadPending: true);

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), .. OpenLocalDetail], "", page =>
        {
            bool Offered() => Shown(page, "try-card-on-next-load");
            string Words() => Shown(page, "local-card-retry-words") ? page.TextOf("local-card-retry-words") : "";

            page.Deliver(WithCompute(models, "automatic", "processor-card-failed", canRetryCard: true));
            var afterFailure = (Offered(), Words());
            // Under Processor only no attempt can be asked for, whatever the last load said.
            page.Deliver(WithCompute(models, "processor-only", "processor-card-failed"));
            var processorOnly = Offered();
            page.Deliver(WithCompute(models, "processor-only", "processor-chosen"));
            var processorOnlyLoaded = Offered();
            // Back on Automatic the fallback still stands though the last load was by choice: offered.
            page.Deliver(WithCompute(models, "automatic", "processor-chosen", canRetryCard: true));
            var backOnAutomatic = (Offered(), page.TextOf("local-last-load"), Shown(page, "local-processing-pending"));
            page.Evaluate<bool>("(() => { const b = document.getElementById('try-card-on-next-load'); b.scrollIntoView({ block: 'center' }); b.focus(); return true; })()");
            page.KeyWithText("Enter", 0x0D, "\r");
            var asked = page.Intents()[^1];
            // Awaiting the answer, two painted frames later, the focus is still on the button pressed.
            var awaiting = page.Evaluate<string>(
                "new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => done(document.activeElement.id))))");
            page.Deliver(armed);
            page.Deliver(Answer(asked, accepted: true, "The next load under Automatic tries the graphics card once more."));
            var whileArmed = (Offered(), Words(), Focused(page), Shown(page, "local-processing-pending"));
            // The armed attempt failed: the fallback stands again and the armed words go.
            page.Deliver(WithCompute(models, "automatic", "processor-card-failed", canRetryCard: true));
            var settledBack = (Offered(), Words());
            page.ClickId("try-card-on-next-load");
            var clicked = page.Intents()[^1];
            page.Deliver(Answer(clicked, accepted: false, "A new graphics-card attempt can be asked for only after Automatic has fallen back to the processor."));
            var refused = (Offered(), page.TextOf("local-card-retry-note"));
            // An attempt that failed before its acceptance arrived: the renewed offer stays.
            page.ClickId("try-card-on-next-load");
            var askedAgain = page.Intents()[^1];
            page.Deliver(armed);
            page.Deliver(WithCompute(models, "automatic", "processor-card-failed", canRetryCard: true));
            page.Deliver(Answer(askedAgain, accepted: true));
            var renewed = (Offered(), Words());
            page.Deliver(WithCompute(models, "automatic", "graphics-card"));
            var onCard = (Offered(), Words());
            return (awaiting, afterFailure, processorOnly, processorOnlyLoaded, backOnAutomatic, asked, whileArmed, settledBack, clicked, refused, renewed, onCard,
                Intents: page.Intents().Length);
        });

        Assert.Equal((true, "Automatic fell back to the processor. The next load can try the graphics card once."), seen.afterFailure);
        Assert.False(seen.processorOnly);
        Assert.False(seen.processorOnlyLoaded);
        // Automatic's next load stays on the processor while the fallback stands, so no change is said to wait for it.
        Assert.Equal((true, "Processor · your choice", false), seen.backOnAutomatic);
        Assert.Equal("try-card-on-next-load", seen.awaiting);
        var asked = JsonNode.Parse(seen.asked)!;
        Assert.Equal("try-card-on-next-load", (string?)asked["name"]);
        Assert.Equal("{}", asked["arguments"]!.ToJsonString());
        Assert.Equal((false, "The next load under Automatic tries the graphics card once.", "local-processing-automatic", false), seen.whileArmed);
        Assert.Equal((true, "Automatic fell back to the processor. The next load can try the graphics card once."), seen.settledBack);
        Assert.Equal("try-card-on-next-load", (string?)JsonNode.Parse(seen.clicked)!["name"]);
        Assert.Equal((true, "A new graphics-card attempt can be asked for only after Automatic has fallen back to the processor."), seen.refused);
        Assert.Equal((true, "Automatic fell back to the processor. The next load can try the graphics card once."), seen.renewed);
        Assert.Equal((false, ""), seen.onCard);
        Assert.Equal(3, seen.Intents);

        // The armed request lives in the host for the run, so a reloaded page says it again.
        var reloaded = Run([.. app.Sent.Select(Deliver), Deliver(armed), .. OpenLocalDetail]);
        Assert.Equal("The next load under Automatic tries the graphics card once.", reloaded.TextOf("local-card-retry-words"));
        Assert.True(reloaded.IsHidden("try-card-on-next-load"));
    }

    // How many of a radiogroup's shown choices lie side by side on its first row, and how many it shows.
    private const string Across = """
        ((id) => {
          const radios = [...document.querySelectorAll('#' + id + ' [role="radio"]')].filter((radio) => radio.getClientRects().length > 0);
          const top = radios.length ? radios[0].getBoundingClientRect().top : 0;
          return { shown: radios.length, across: radios.filter((radio) => Math.abs(radio.getBoundingClientRect().top - top) < 1).length };
        })
        """;

    // What a user would see wrong in the Local detail and its delay popover: overflow sideways, words cut, a control
    // covered or out of reach, a choice missing, the two radiogroups laid out apart, or the popover leaving the window.
    private const string Faults = $$"""
        (() => {
          const faults = [];
          const across = {{Across}};
          const sets = across('local-model-sets');
          const processing = across('local-processing-choices');
          if (document.getElementById('local-engine-card').getClientRects().length) {
            if (sets.shown !== 2 || processing.shown !== 2) faults.push('Model set shows ' + sets.shown + ' and the processing choice ' + processing.shown + ' of 2 choices');
            else if (sets.across !== processing.across) faults.push('the processing choices lie ' + processing.across + ' across under Model set ' + sets.across + ' across');
          }
          const main = document.querySelector('main');
          if (main.scrollWidth > main.clientWidth + 1) faults.push('the window scrolls sideways by ' + (main.scrollWidth - main.clientWidth));
          const page = document.querySelector('#engines-view > .page');
          if (!page.hidden && page.scrollWidth > page.clientWidth + 1) faults.push('Engines scrolls sideways by ' + (page.scrollWidth - page.clientWidth));
          for (const element of document.querySelectorAll('#local-processing-field, #local-processing-field [role="radio"], #local-processing-field .choice-text, #local-processing-hint, #local-processing-pending, #local-card-retry-words, #try-card-on-next-load, #local-last-load-field, #local-model-sets [role="radio"]')) {
            if (!element.getClientRects().length) continue;
            if (element.scrollWidth > element.clientWidth + 1) faults.push((element.id || element.className) + ' overflows by ' + (element.scrollWidth - element.clientWidth));
            if (element.matches('button')) {
              element.scrollIntoView({ block: 'nearest' });
              const box = element.getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
              if (!hit || !element.contains(hit)) faults.push(element.id + ' is covered by ' + (hit?.id || hit?.className || 'nothing'));
            }
          }
          for (const popover of document.querySelectorAll('.delay-popover:not([hidden])')) {
            const box = popover.getBoundingClientRect();
            if (box.left < 0 || box.top < 0 || box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5) faults.push(popover.id + ' leaves the window');
            if (popover.scrollWidth > popover.clientWidth + 1) faults.push(popover.id + ' overflows');
          }
          return faults;
        })()
        """;

    [Theory]
    [InlineData(1280, 800, TextSize.Standard, "light", null)]
    [InlineData(800, 580, TextSize.Standard, "dark", 1)]
    [InlineData(800, 580, TextSize.Largest, "light", 1)]
    [InlineData(1280, 800, TextSize.Largest, "dark", null)]
    [InlineData(1600, 900, TextSize.Standard, "light", 2)]
    public void Operated_by_pointer_and_keys_the_processing_choice_the_retry_and_the_delay_popover_fit(int width, int height, TextSize size, string theme,
        int? across)
    {
        using var storage = new ScratchFolder();
        using var app = App(storage, downloaded: true, StandInGraphics.Nvidia(8 * 1024));
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True(Ask(app, "choose-engine", 900, """{"engine":"local"}"""));
        var view = app.View.DeepClone().AsObject();
        view["theme"]!["shown"] = theme;
        var models = Latest(app);
        var chosenEntry = WindowMessages.Entry(new TranscriptEntry(
            1, 4, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(2_600),
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local,
            Steps: new StepTimes(TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(1_600), TimeSpan.FromMilliseconds(300),
                TimeSpan.FromMilliseconds(300), LocalModelsHardware.ProcessorByChoice)));

        var seen = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString()), Deliver(chosenEntry)], "", page =>
        {
            var faults = new List<string>();
            void Look(string at) => faults.AddRange(page.Evaluate<string[]>(Faults).Select(fault => at + ": " + fault));
            page.ClickId("entry-1-delay-button");
            var hint = page.TextOf("entry-1-delay-steps-hint");
            Look("Delay popover");
            page.Key("Escape", 0x1B);
            page.ClickId("nav-engines");
            page.ClickId("local-engine-row");
            page.Deliver(WithCompute(models, "processor-only", "graphics-card", reloadPending: true));
            Look("Processor only waiting");
            var laidOut = page.Evaluate<JsonObject>("(() => { const across = " + Across + "; return { sets: across('local-model-sets').across, processing: across('local-processing-choices').across }; })()");
            page.ClickId("local-processing-automatic");
            var picked = page.Intents()[^1];
            page.Deliver(WithCompute(models, "automatic", "processor-card-failed", canRetryCard: true));
            page.Deliver(Answer(picked, accepted: true));
            Look("Retry offered");
            page.ClickId("try-card-on-next-load");
            var asked = page.Intents()[^1];
            page.Deliver(WithCompute(models, "automatic", "processor-card-failed", retryArmed: true, reloadPending: true));
            page.Deliver(Answer(asked, accepted: true));
            Look("Retry armed");
            page.Key("ArrowRight", 0x27);
            var keyed = page.Intents()[^1];
            var keyedFocus = Focused(page);
            Look("Processor only asked");
            return (Faults: faults.ToArray(), Hint: hint, Picked: picked, Asked: asked, Keyed: keyed, KeyedFocus: keyedFocus,
                LaidOut: ((int)laidOut["sets"]!, (int)laidOut["processing"]!));
        });

        // Too narrow for two choices side by side, both radiogroups stack together and are operated stacked; wide, both lie side by side.
        if (across is { } expected)
        {
            Assert.Equal((expected, expected), seen.LaidOut);
        }

        Assert.True(seen.Faults.Length == 0, string.Join(Environment.NewLine, seen.Faults));
        Assert.Equal("The models ran on the processor by your choice.", seen.Hint);
        Assert.Equal("""{"processing":"automatic"}""", JsonNode.Parse(seen.Picked)!["arguments"]!.ToJsonString());
        Assert.Equal("try-card-on-next-load", (string?)JsonNode.Parse(seen.Asked)!["name"]);
        Assert.Equal("""{"processing":"processor-only"}""", JsonNode.Parse(seen.Keyed)!["arguments"]!.ToJsonString());
        Assert.Equal("local-processing-processor-only", seen.KeyedFocus);
    }
}
