using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Engines' `Model set` choice, the header's Engine chip, the download toast and Session's Engine setup row over both
/// built-in sets, given only what the composed app sent (G1, G2, G21, L5, P3, P5, State Models).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class LocalEnginePresetsPageTests
{
    private const long MiB = 1 << 20;

    // Sizes the page's one-decimal words tell apart: Standard's own file alone is 1.0 MB, every file of it 5.0 MB.
    private static ScriptedModelSource Source() =>
        new(0, ("recognition.bin", 3 * (int)MiB), (StandardModel, (int)MiB), (HighQualityModel, 2_621_440), ("voice.onnx", (int)MiB));

    // The composed app over both sets in a models folder holding `placed` sets' files, this PC's graphics as given.
    private static AppRig App(ScriptedModelSource source, StandInGraphics graphics, params string[] placed) =>
        new(openLocalModels: path =>
        {
            foreach (var translation in placed)
            {
                Place(source, path, FilesOf(source, translation));
            }

            return OpenTwoSets(path, source);
        }, graphics: graphics);

    private static readonly PageStep[] OpenLocalDetail = [Click("nav-engines"), Click("local-engine-row")];

    private static string Tag(PageRun page, string id) => Regex.Match(page.Dom, $"<\\w+[^>]*\\bid=\"{id}\"[^>]*>").Value;

    private static JsonObject[] Intents(PageRun page) =>
        [.. page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == "intent")];

    public static TheoryData<string, string> Graphics => new()
    {
        { "nvidia-8", "standard" },
        { "nvidia-16", "high-quality" },
        { "intel", "standard" },
        { "nvidia-no-driver", "standard" },
        { "unread", "standard" },
    };

    private static StandInGraphics GraphicsNamed(string name) => name switch
    {
        "nvidia-8" => StandInGraphics.Nvidia(8 * 1024),
        "nvidia-16" => StandInGraphics.Nvidia(16_376),
        "intel" => new(new([new("Intel(R) UHD Graphics", 0x8086, 128 * MiB)], CudaDriverInstalled: false)),
        "nvidia-no-driver" => new(new([new("NVIDIA GeForce RTX 3060", PcGraphics.NvidiaVendorId, 12 * 1024 * MiB)], CudaDriverInstalled: false)),
        _ => new(null),
    };

    [Theory]
    [MemberData(nameof(Graphics))]
    public void Each_set_shows_its_size_and_hardware_and_the_recommended_one_follows_this_pcs_graphics(string graphics, string recommended)
    {
        var source = Source();
        using var app = App(source, GraphicsNamed(graphics));
        app.PageLoaded();
        PageStep[] shown = [.. app.Sent.Select(Deliver), .. OpenLocalDetail];

        var standard = Run([.. shown, Click("local-model-set-standard")]);
        Assert.Equal(recommended == "standard" ? "Recommended" : "", standard.TextOf("local-model-set-standard-recommended"));
        Assert.Equal(recommended == "high-quality" ? "Recommended" : "", standard.TextOf("local-model-set-high-quality-recommended"));
        Assert.StartsWith("5.0 MB", standard.TextOf("local-model-set-standard-state"), StringComparison.Ordinal);
        Assert.StartsWith("6.5 MB", standard.TextOf("local-model-set-high-quality-state"), StringComparison.Ordinal);
        Assert.Contains("8 GB NVIDIA graphics card", standard.TextOf("local-model-hardware"), StringComparison.Ordinal);
        Assert.DoesNotContain("RTX 4080", standard.TextOf("local-model-hardware"), StringComparison.Ordinal);
        Assert.False(standard.IsHidden("local-model-hardware"));
        Assert.True(standard.IsHidden("local-model-set-caution"));
        Assert.Contains("Not downloaded · 5.0 MB download", standard.TextOf("local-model-status"), StringComparison.Ordinal);

        var highQuality = Run([.. shown, Click("local-model-set-high-quality")]);
        Assert.Contains("GeForce RTX 4080 (16 GB)", highQuality.TextOf("local-model-hardware"), StringComparison.Ordinal);
        Assert.Contains("Not downloaded · 6.5 MB download", highQuality.TextOf("local-model-status"), StringComparison.Ordinal);
        Assert.Equal(recommended == "standard", !highQuality.IsHidden("local-model-set-caution"));
        if (recommended == "standard")
        {
            Assert.Contains("12 GB or more", highQuality.TextOf("local-model-set-caution"), StringComparison.Ordinal);
        }

        // The line above the sets names what was read: a card by its name and whole gigabytes, or that nothing could be.
        var said = standard.TextOf("local-graphics");
        Assert.Equal(graphics switch
        {
            "nvidia-8" => "This PC: NVIDIA GeForce RTX · 8 GB of graphics memory.",
            "nvidia-16" => "This PC: NVIDIA GeForce RTX · 16 GB of graphics memory.",
            "intel" => "This PC: Intel(R) UHD Graphics · not an NVIDIA graphics card.",
            "nvidia-no-driver" => "This PC: NVIDIA GeForce RTX 3060 · NVIDIA's display driver was not found.",
            _ => "This PC's graphics memory could not be read.",
        }, said);
    }

    [Fact]
    public async Task A_second_set_shown_downloaded_cancelled_failed_and_finished_leaves_the_set_in_use_ready_and_toasts_only_its_verified_end()
    {
        var source = Source();
        using var app = App(source, StandInGraphics.Nvidia(16_376), HighQualityModel);
        app.PageLoaded();
        Assert.Equal("high-quality", (string?)Latest(app)["activeSet"]);
        Assert.True(Ask(app, "choose-engine", 900, """{"engine":"local"}"""));
        PageStep[] Sent() => [InstallPageTimers(), .. app.Sent.Select(Deliver)];

        // Picking Standard while High quality serves only shows it: no intent, its download offered, High quality still ready.
        var shown = Run([.. Sent(), .. OpenLocalDetail, Click("local-model-set-standard")]);
        Assert.Empty(Intents(shown));
        Assert.Equal("Download Standard", shown.TextOf("download-local-models-words"));
        Assert.Equal("High quality stays active while Standard downloads, then Standard is used from the next utterance.",
            shown.TextOf("local-model-set-meanwhile"));
        Assert.Equal("Ready", shown.TextOf("local-engine-readiness"));
        Assert.Contains("aria-checked=\"true\"", Tag(shown, "local-model-set-standard"), StringComparison.Ordinal);

        // Pressing it asks for Standard's download by name.
        var pressed = Run([.. Sent(), .. OpenLocalDetail, Click("local-model-set-standard"), Click("download-local-models")]);
        var download = Assert.Single(Intents(pressed));
        Assert.Equal("download-local-models", (string?)download["name"]);
        Assert.Equal("standard", (string?)download["arguments"]!["set"]);

        var hold = source.HoldInBody(StandardModel);
        Assert.True(Ask(app, "download-local-models", 901, """{"set":"standard"}"""));
        await hold.Reached;
        WaitFor(app, state => (string?)state["downloadingSet"] == "standard");
        AssertInUseStaysReady(Run([.. Sent(), .. OpenLocalDetail]), "High quality");
        // The download can be cancelled from either set's detail.
        var elsewhere = Run([.. Sent(), .. OpenLocalDetail, Click("local-model-set-high-quality"), RevealNearest("cancel-local-models-download"),
            Click("cancel-local-models-download")]);
        Assert.Equal(["cancel-local-models-download"], Intents(elsewhere).Select(intent => (string?)intent["name"]));
        Assert.True(Ask(app, "cancel-local-models-download", 902));
        WaitFor(app, state => state["downloadingSet"] is null);
        var cancelled = Run(Sent());
        AssertInUseStaysReady(cancelled, "High quality");
        Assert.DoesNotContain(ToastsShown(cancelled), Downloaded);

        var failing = source.HoldInBody(StandardModel);
        Assert.True(Ask(app, "download-local-models", 903, """{"set":"standard"}"""));
        await failing.Reached;
        failing.Fail();
        WaitFor(app, state => state["downloadingSet"] is null && (string?)state["download"]!["outcome"] == "failed");
        var failed = Run(Sent());
        AssertInUseStaysReady(failed, "High quality");
        Assert.DoesNotContain(ToastsShown(failed), Downloaded);

        Assert.True(Ask(app, "download-local-models", 904, """{"set":"standard"}"""));
        WaitFor(app, state => (string?)state["activeSet"] == "standard" && (bool)state["ready"]!);
        var finished = Run(Sent());
        Assert.Equal(["Standard models downloaded · Local engine is ready."], ToastsShown(finished).Where(Downloaded));
        AssertInUseStaysReady(finished, "Standard");
        // On Engines the detail itself says it: no toast.
        Assert.DoesNotContain(ToastsShown(Run([InstallPageTimers(), Click("nav-engines"), .. app.Sent.Select(Deliver)])), Downloaded);
    }

    // The download's toast, apart from the engine selection's own.
    private static bool Downloaded(string toast) => toast.Contains("downloaded", StringComparison.Ordinal);

    // The engine in use stays Ready on its card, its list row and the chip, the chip's line names no set or download, and
    // its hover words and the menu's Local row name the set in use.
    private static void AssertInUseStaysReady(PageRun page, string inUse)
    {
        Assert.Equal("Ready", page.TextOf("local-engine-readiness"));
        Assert.Contains("Ready", page.TextOf("local-engine-row"), StringComparison.Ordinal);
        Assert.Equal("Local engine", page.TextOf("engine-name"));
        Assert.Equal("Local", page.TextOf("engine-kind"));
        Assert.True(page.IsHidden("engine-readiness"));
        Assert.Contains("title=\"Local engine · Local · " + inUse + " model set\"", Tag(page, "engine-chip"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_removal_asks_with_exactly_what_it_frees_names_a_stop_only_for_the_set_in_use_and_closes_when_its_set_changes()
    {
        var source = Source();
        using var app = App(source, StandInGraphics.Nvidia(16_376), StandardModel, HighQualityModel);
        app.PageLoaded();
        Assert.True(Ask(app, "choose-engine", 900, """{"engine":"local"}"""));
        var models = Latest(app);
        Assert.Equal("high-quality", (string?)models["activeSet"]);
        var translating = app.View.DeepClone().AsObject();
        translating["outgoing"]!["mode"] = "translating";
        PageStep[] shown = [.. app.Sent.Select(Deliver), Deliver(translating.ToJsonString()), .. OpenLocalDetail];

        // Standard, not in use, is removed from High quality's detail (picking it would choose it), and frees only its own
        // file: the files High quality also names stay.
        var standard = Run([.. shown, RevealNearest("remove-other-local-models"), Click("remove-other-local-models")]);
        Assert.Equal("Remove the Standard models? This frees 1.0 MB. Getting them back is a new download.", standard.TextOf("local-remove-question"));
        Assert.Equal("keep-local-models", standard.FocusedId);
        Assert.Empty(Intents(standard));

        var inUse = Run([.. shown, RevealNearest("remove-local-models"), Click("remove-local-models")]);
        Assert.Equal("Remove the High quality models? This frees 2.5 MB. Getting them back is a new download. Translating will stop.",
            inUse.TextOf("local-remove-question"));

        // Nothing of a set left to free is said as a partial download, never "0.0 MB".
        var nothing = models.DeepClone().AsObject();
        SetIn(nothing, "standard")["removableBytes"] = 0;
        var partial = Run([.. shown, Deliver(nothing.ToJsonString()), RevealNearest("remove-other-local-models"), Click("remove-other-local-models")]);
        Assert.Equal("Remove the partly downloaded Standard models? Getting them back is a new download.", partial.TextOf("local-remove-question"));

        // Less than a tenth of a megabyte is never said as "0.0 MB".
        var tiny = models.DeepClone().AsObject();
        SetIn(tiny, "standard")["removableBytes"] = 1024;
        var little = Run([.. shown, Deliver(tiny.ToJsonString()), RevealNearest("remove-other-local-models"), Click("remove-other-local-models")]);
        Assert.DoesNotContain("0.0 MB", little.TextOf("local-remove-question"), StringComparison.Ordinal);

        // A set picked while a question is open closes it: the question was about what was in use before.
        var picked = Run([.. shown, RevealNearest("remove-other-local-models"), Click("remove-other-local-models"), Click("local-model-set-standard")]);
        Assert.True(picked.IsHidden("local-remove-confirm"));
        Assert.Equal(["choose-local-model-set"], Intents(picked).Select(intent => (string?)intent["name"]));

        // Escape keeps, and focus returns to the button that asked.
        var kept = Run([.. shown, RevealNearest("remove-other-local-models"), Click("remove-other-local-models"),
            PressKey("keep-local-models", "Escape")]);
        Assert.True(kept.IsHidden("local-remove-confirm"));
        Assert.Equal("remove-other-local-models", kept.FocusedId);
        Assert.Empty(Intents(kept));

        // The asked set losing its files underneath closes the question; confirming sends the removal for the asked set.
        var gone = models.DeepClone().AsObject();
        SetIn(gone, "standard")["onDisk"] = false;
        SetIn(gone, "standard")["ready"] = false;
        var closed = Run([.. shown, RevealNearest("remove-other-local-models"), Click("remove-other-local-models"),
            Deliver(gone.ToJsonString())]);
        Assert.True(closed.IsHidden("local-remove-confirm"));
        // The asked set coming into use underneath, its files still there, closes the question too; a new size rewords it.
        var promoted = models.DeepClone().AsObject();
        promoted["activeSet"] = "standard";
        var nowInUse = Run([.. shown, RevealNearest("remove-other-local-models"), Click("remove-other-local-models"), Deliver(promoted.ToJsonString())]);
        Assert.True(nowInUse.IsHidden("local-remove-confirm"));
        var resized = models.DeepClone().AsObject();
        SetIn(resized, "standard")["removableBytes"] = 2 * MiB;
        var reworded = Run([.. shown, RevealNearest("remove-other-local-models"), Click("remove-other-local-models"), Deliver(resized.ToJsonString())]);
        Assert.Equal("Remove the Standard models? This frees 2.0 MB. Getting them back is a new download.", reworded.TextOf("local-remove-question"));
        var confirmed = Run([.. shown, RevealNearest("remove-other-local-models"), Click("remove-other-local-models"),
            Click("confirm-remove-local-models")]);
        var removal = Assert.Single(Intents(confirmed));
        Assert.Equal("remove-local-models", (string?)removal["name"]);
        Assert.Equal("standard", (string?)removal["arguments"]!["set"]);
    }

    [Fact]
    public void A_ready_set_is_chosen_by_key_and_a_refused_save_returns_the_choice_to_the_set_in_use()
    {
        var source = Source();
        using var app = App(source, StandInGraphics.Nvidia(16_376), StandardModel, HighQualityModel);
        app.PageLoaded();
        PageStep[] shown = [.. app.Sent.Select(Deliver), .. OpenLocalDetail];

        var seen = OperateAtCssViewport(1280, 800, shown, "", page =>
        {
            page.ClickId("local-model-set-high-quality");
            var clicked = page.Intents();
            page.Key("ArrowLeft", 0x25);
            var chosen = page.Intents();
            var id = (long)JsonNode.Parse(chosen[^1])!["id"]!;
            page.Deliver(JsonSerializer.Serialize(new { type = "answer", id, accepted = false, reason = "The model set could not be saved for this PC." }));
            return (Clicked: clicked, Chosen: chosen, Focused: page.Evaluate<string>("document.activeElement.id"),
                Checked: page.Evaluate<string>("document.querySelector('#local-model-sets [aria-checked=\"true\"]').id"),
                Note: page.TextOf("local-model-set-note"));
        });

        // Clicking the set in use asks nothing; the arrow key onto ready Standard chooses it.
        Assert.Empty(seen.Clicked);
        var choice = JsonNode.Parse(Assert.Single(seen.Chosen))!;
        Assert.Equal("choose-local-model-set", (string?)choice["name"]);
        Assert.Equal("standard", (string?)choice["arguments"]!["set"]);
        Assert.Equal("local-model-set-high-quality", seen.Checked);
        Assert.Equal("local-model-set-high-quality", seen.Focused);
        Assert.Equal("The model set could not be saved for this PC.", seen.Note);
    }

    [Fact]
    public void Sessions_setup_row_names_the_chosen_set_starts_its_download_and_leads_to_the_choice_and_to_Gemini()
    {
        var source = Source();
        using var app = App(source, StandInGraphics.Nvidia(8 * 1024));
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True(Ask(app, "choose-engine", 900, """{"engine":"local"}"""));
        PageStep[] shown = [.. app.Sent.Select(Deliver)];

        var row = Run(shown);
        Assert.StartsWith("Standard (recommended) · Not downloaded · 5.0 MB download", row.TextOf("setup-engine-state"), StringComparison.Ordinal);
        Assert.Contains("8 GB NVIDIA graphics card", row.TextOf("setup-engine-note"), StringComparison.Ordinal);
        // Every set's size is shown before a download starts here, not only the chosen one's (G2).
        Assert.Contains("Also offered: High quality · 6.5 MB.", row.TextOf("setup-engine-note"), StringComparison.Ordinal);
        Assert.Equal("Download Standard", row.TextOf("setup-engine"));
        Assert.False(row.IsHidden("choose-model-set-from-setup"));
        Assert.False(row.IsHidden("use-gemini-from-setup"));

        var started = Run([.. shown, Click("setup-engine")]);
        var download = Assert.Single(Intents(started));
        Assert.Equal("download-local-models", (string?)download["name"]);
        Assert.Equal("{}", download["arguments"]!.ToJsonString());

        var led = Run([.. shown, Click("choose-model-set-from-setup")]);
        Assert.False(led.IsHidden("engines-view"));
        Assert.Equal("local-model-set-standard", led.FocusedId);

        var gemini = Run([.. shown, Click("use-gemini-from-setup")]);
        Assert.Equal("gemini-key", gemini.FocusedId);
    }

    // The host's acceptance of the intent the page posted as `intent`.
    private static string Accepted(string intent) =>
        JsonSerializer.Serialize(new { type = "answer", id = (long)JsonNode.Parse(intent)!["id"]!, accepted = true, reason = (string?)null });

    // What a user would see wrong around the model sets now: overflow sideways, a set's words cut, a control covered or
    // out of reach, or the chip's line overflowing.
    private const string Faults = """
        (() => {
          const faults = [];
          const page = document.querySelector('#engines-view > .page');
          const main = document.querySelector('main');
          if (main.scrollWidth > main.clientWidth + 1) faults.push('the window scrolls sideways by ' + (main.scrollWidth - main.clientWidth));
          if (!page.hidden && page.scrollWidth > page.clientWidth + 1) faults.push('Engines scrolls sideways by ' + (page.scrollWidth - page.clientWidth));
          for (const element of document.querySelectorAll('#local-model-set-field, #local-model-sets [role="radio"], #local-model-sets .choice-text, #local-model-set-caution, #local-model-set-meanwhile, #download-local-models, #setup-engine, #choose-model-set-from-setup, #use-gemini-from-setup')) {
            if (!element.getClientRects().length) continue;
            if (element.scrollWidth > element.clientWidth + 1) faults.push((element.id || element.className) + ' overflows by ' + (element.scrollWidth - element.clientWidth));
            if (element.matches('button')) {
              element.scrollIntoView({ block: 'nearest' });
              const box = element.getBoundingClientRect();
              const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
              if (!hit || !element.contains(hit)) faults.push(element.id + ' is covered by ' + (hit?.id || hit?.className || 'nothing'));
            }
          }
          const chip = document.getElementById('engine-chip');
          if (chip.scrollWidth > chip.clientWidth + 1) faults.push('the chip overflows');
          return faults;
        })()
        """;

    [Theory]
    [InlineData(1280, 800, TextSize.Standard, "light")]
    [InlineData(800, 580, TextSize.Standard, "dark")]
    [InlineData(800, 580, TextSize.Largest, "light")]
    [InlineData(1280, 800, TextSize.Largest, "dark")]
    public void Operated_by_pointer_and_keys_the_sets_their_actions_the_chip_and_the_setup_row_fit_and_answer(int width, int height, TextSize size, string theme)
    {
        var source = Source();
        using var app = App(source, StandInGraphics.Nvidia(8 * 1024), HighQualityModel);
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True(Ask(app, "choose-engine", 900, """{"engine":"local"}"""));
        var view = app.View.DeepClone().AsObject();
        view["theme"]!["shown"] = theme;
        var models = Latest(app);
        // Standard downloading beside High quality, as the host says it mid-download.
        var downloading = models.DeepClone().AsObject();
        downloading["downloadingSet"] = "standard";
        downloading["download"] = new JsonObject { ["set"] = "standard", ["outcome"] = null };
        SetIn(downloading, "standard")["arrivedBytes"] = 2 * MiB;
        foreach (var set in downloading["sets"]!.AsArray())
        {
            set!["keptBytes"] = null;
            set["removableBytes"] = null;
        }

        // High quality unready and chosen: the setup row offers its download, the choice, and Gemini.
        var unready = models.DeepClone().AsObject();
        unready["ready"] = false;
        unready["onDisk"] = false;
        SetIn(unready, "high-quality")["ready"] = false;
        SetIn(unready, "high-quality")["onDisk"] = false;
        unready["recommendedSet"] = "standard";

        var seen = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString())], "", page =>
        {
            var faults = new List<string>();
            void Look(string at) => faults.AddRange(page.Evaluate<string[]>(Faults).Select(fault => at + ": " + fault));
            page.ClickId("nav-engines");
            page.ClickId("local-engine-row");
            page.ClickId("local-model-set-high-quality");
            Look("High quality in use");
            page.Key("ArrowRight", 0x27);
            var focused = page.Evaluate<string>("document.activeElement.id");
            Look("Standard shown");
            page.ClickId("download-local-models");
            var intents = page.Intents();
            page.Deliver(downloading.ToJsonString());
            page.Deliver(Accepted(intents[^1]));
            Look("Standard downloading");
            var readiness = page.TextOf("local-engine-readiness");
            page.ClickId("engine-chip");
            var menuRow = page.TextOf("engine-menu-local");
            page.Key("Escape", 0x1B);
            page.ClickId("cancel-local-models-download");
            var cancel = page.Intents()[^1];
            page.Deliver(models.ToJsonString());
            page.Deliver(Accepted(cancel));
            page.ClickId("local-model-set-high-quality");
            page.ClickId("remove-local-models");
            var asked = (Focused: page.Evaluate<string>("document.activeElement.id"), Question: page.TextOf("local-remove-question"));
            Look("Removal asked");
            page.Key("Escape", 0x1B);
            var kept = (Focused: page.Evaluate<string>("document.activeElement.id"),
                Open: !page.Evaluate<bool>("document.getElementById('local-remove-confirm').hidden"), Intents: page.Intents().Length);
            page.Deliver(unready.ToJsonString());
            page.ClickId("nav-session");
            Look("Session setup");
            page.ClickId("choose-model-set-from-setup");
            var landed = page.Evaluate<string>("document.activeElement.id");
            return (Faults: faults.ToArray(), Focused: focused, Intents: intents, Readiness: readiness, MenuRow: menuRow, Landed: landed,
                Cancel: cancel, Asked: asked, Kept: kept);
        });

        Assert.True(seen.Faults.Length == 0, string.Join(Environment.NewLine, seen.Faults));
        Assert.Equal("local-model-set-standard", seen.Focused);
        var download = JsonNode.Parse(Assert.Single(seen.Intents))!;
        Assert.Equal("download-local-models", (string?)download["name"]);
        Assert.Equal("standard", (string?)download["arguments"]!["set"]);
        Assert.Equal("Ready", seen.Readiness);
        Assert.Contains("High quality model set", seen.MenuRow, StringComparison.Ordinal);
        Assert.Equal("local-model-set-high-quality", seen.Landed);
        Assert.Equal("cancel-local-models-download", (string?)JsonNode.Parse(seen.Cancel)!["name"]);
        Assert.Equal("keep-local-models", seen.Asked.Focused);
        // Standard holds nothing of its own, so removing High quality frees every file.
        Assert.StartsWith("Remove the High quality models? This frees 6.5 MB.", seen.Asked.Question, StringComparison.Ordinal);
        Assert.Equal(("remove-local-models", false, 2), seen.Kept);
    }

    // The Engine menu as a user sees it: each row's words in their colours (the ready set's words beside amber's), and
    // whatever spills past a row or the menu's edge.
    private const string EngineMenuSeen = """
        (() => {
          const colour = token => {
            const probe = document.createElement('span');
            probe.style.color = 'var(' + token + ')';
            document.getElementById('engine-menu').append(probe);
            const value = getComputedStyle(probe).color;
            probe.remove();
            return value;
          };
          const menu = document.getElementById('engine-menu');
          const edge = menu.getBoundingClientRect().right;
          const faults = [];
          for (const item of menu.querySelectorAll('.menu-item')) {
            if (item.scrollWidth > item.clientWidth + 1) faults.push(item.id + ' overflows by ' + (item.scrollWidth - item.clientWidth));
            const name = item.querySelector('.menu-item-name');
            if (name.scrollWidth > name.clientWidth + 1) faults.push(item.id + ' cuts its name');
            const end = item.querySelector('.end');
            if (!end && item.id !== 'engine-menu-manage') faults.push(item.id + ' has no end tag');
            if (end && end.getBoundingClientRect().right > edge + 0.5) faults.push(item.id + ' ends past the menu by ' + Math.round(end.getBoundingClientRect().right - edge));
          }
          const local = document.getElementById('engine-menu-local');
          const setWords = [...local.querySelectorAll('span')].find(span => span.children.length === 0 && span.textContent.includes('model set'));
          // Cut words still show a sign that they are cut: at least an ellipsis' room.
          const ellipsis = Math.ceil(parseFloat(getComputedStyle(setWords ?? local).fontSize) * 1.5);
          if (setWords && setWords.getBoundingClientRect().width < ellipsis) faults.push('the set words are hidden in ' + setWords.getBoundingClientRect().width + ' px');
          const cause = document.querySelector('#engine-menu-gemini .menu-cause');
          return {
            faults,
            open: !menu.hidden && menu.getClientRects().length > 0,
            tag: local.querySelector('.tag').textContent,
            setWords: setWords?.textContent ?? '',
            setColour: setWords ? getComputedStyle(setWords).color : '',
            causeColour: cause ? getComputedStyle(cause).color : '',
            secondary: colour('--text-2'),
            amber: colour('--amber'),
          };
        })()
        """;

    private sealed record EngineMenuLook(string[] Faults, bool Open, string Tag, string SetWords, string SetColour, string CauseColour, string Secondary, string Amber);

    [Theory]
    [InlineData("light", TextSize.Standard)]
    [InlineData("dark", TextSize.Standard)]
    [InlineData("dark", TextSize.Largest)]
    public void The_engine_menus_ready_local_row_names_its_set_in_secondary_words_and_fits_wide_and_narrow(string theme, TextSize size)
    {
        var source = Source();
        using var app = App(source, StandInGraphics.Nvidia(16_376), HighQualityModel);
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True(Ask(app, "choose-engine", 900, """{"engine":"local"}"""));
        var view = app.View.DeepClone().AsObject();
        view["theme"]!["shown"] = theme;
        // Gemini chosen and not yet in effect: Local's row says Keep selected, Gemini's Preparing….
        var switching = view.DeepClone().AsObject();
        switching["engine"]!["savedName"] = "gemini";
        // Local chosen again while Gemini is in effect: Local's row says Preparing….
        var returning = view.DeepClone().AsObject();
        returning["engine"]!["name"] = "gemini";
        returning["engine"]!["label"] = "Gemini";
        returning["engine"]!["isLocal"] = false;

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString())], "", page =>
        {
            var looks = new List<(string At, EngineMenuLook Look)>();
            void Look(string at) => looks.Add((at, page.Evaluate<EngineMenuLook>(EngineMenuSeen)));
            foreach (var (width, height) in new[] { (1280, 800), (320, 500) })
            {
                page.ResizeViewport(width, height);
                page.Deliver(view.ToJsonString());
                page.ClickId("engine-chip");
                Look(width + "x" + height + " opened by pointer");
                page.Key("Escape", 0x1B);
                page.Deliver(switching.ToJsonString());
                page.Evaluate<bool>("(document.getElementById('engine-chip').focus(), true)");
                page.KeyWithText("Enter", 0x0D, "\r");
                Look(width + "x" + height + " opened by Enter while switching");
                page.Key("Escape", 0x1B);
                page.Deliver(returning.ToJsonString());
                page.ClickId("engine-chip");
                Look(width + "x" + height + " opened by pointer while Local prepares");
                page.Key("Escape", 0x1B);
            }

            return looks;
        });

        Assert.Equal(["Local", "Keep selected", "Preparing…", "Local", "Keep selected", "Preparing…"], seen.Select(seen => seen.Look.Tag));
        var problems = new List<string>();
        foreach (var (at, look) in seen)
        {
            if (!look.Open) problems.Add(at + ": the menu is not open");
            problems.AddRange(look.Faults.Select(fault => at + ": " + fault));
            if (look.SetWords != "High quality model set") problems.Add(at + ": the Local row names \"" + look.SetWords + "\"");
            // The set in use is neutral information; amber stays with what keeps an engine from serving.
            if (look.SetColour != look.Secondary) problems.Add($"{at}: the set's words are {look.SetColour}, not secondary {look.Secondary}");
            if (look.CauseColour != look.Amber) problems.Add($"{at}: Gemini's cause is {look.CauseColour}, not amber {look.Amber}");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }
}
