using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Engine chip and menu say why an engine is not ready while keeping whether it is local or cloud (G1, G21); the
/// Gemini card's checking, re-checking, removal and replacement states; the Local card's removal question; and the
/// switch hint under the ready engine that is not selected (G2, G3).
/// </summary>
public sealed class EngineChipAndKeyPageTests
{
    private const long Total = 4 * 1024 * 1024;
    private const string Candidate = "synthetic-chip-key-T7U8";

    private static string Models(bool ready, bool onDisk, long? arrived = null, string? failure = null, long? kept = null) =>
        WindowMessages.LocalModels(new LocalModelsState(ready, onDisk, Total, arrived, failure), removing: false, keptBytes: kept);

    private static string Key(bool stored, bool isChecked = true) =>
        EngineMessages.CloudKey(EngineName.Gemini, stored ? GeminiKeyStatus.Saved(Candidate, isChecked) : default, false, null);

    private static string View(AppRig rig, string engine, bool ready)
    {
        var view = rig.View.DeepClone().AsObject();
        var shown = view["engine"]!.AsObject();
        shown["name"] = engine;
        shown["label"] = engine == "local" ? "Local engine" : "Gemini";
        shown["isLocal"] = engine == "local";
        shown["ready"] = ready;
        shown["savedName"] = engine;
        shown["preparingSubject"] = null;
        return view.ToJsonString();
    }

    private static JsonObject[] Intents(PageRun page) => page.Posted.Select(text => JsonNode.Parse(text)!.AsObject())
        .Where(message => (string?)message["type"] == "intent").ToArray();

    private const string ChipInspection = """
        function inspectPage({ Kind, Cause }) {
          const chip = document.getElementById('engine-chip');
          const kind = document.getElementById('engine-kind');
          const cause = document.getElementById('engine-readiness');
          const rect = chip.getBoundingClientRect();
          const header = document.querySelector('.status').getBoundingClientRect();
          if (rect.left < header.left || rect.right > header.right) throw new Error('The chip leaves the header');
          if (chip.scrollWidth > chip.clientWidth + 1) throw new Error('The chip overflows: ' + chip.scrollWidth + ' > ' + chip.clientWidth);
          for (const part of [kind, cause]) {
            const box = part.getBoundingClientRect();
            if (!isRenderedVisible(part)) throw new Error('#' + part.id + ' is not shown');
            if (box.left < rect.left - 0.5 || box.right > rect.right + 0.5 || box.top < rect.top - 0.5 || box.bottom > rect.bottom + 0.5)
              throw new Error('#' + part.id + ' leaves the chip');
          }
          if (kind.scrollWidth > kind.clientWidth + 1) throw new Error('#engine-kind is cut');
          // On one line beside the name and kind, a cause the chip cannot hold is cut with a sign and whole on hover.
          if (cause.scrollWidth > cause.clientWidth + 1 && (getComputedStyle(cause).textOverflow !== 'ellipsis' || !chip.title.includes(Cause)))
            throw new Error('#engine-readiness is cut without its whole words on hover');
          if (kind.textContent !== Kind || cause.textContent !== Cause)
            throw new Error('The chip says ' + kind.textContent + ' / ' + cause.textContent + ', not ' + Kind + ' / ' + Cause);
        }
        """;

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void The_chip_keeps_Local_or_Cloud_and_says_the_short_cause_of_an_unready_engine_without_overflowing(int width, int height)
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var page = RunAtCssViewport(width, height, [
            .. rig.Sent.Select(Deliver), Deliver(Key(false)), Deliver(Models(false, false)), Deliver(View(rig, "local", false)),
            Inspect(new { Kind = "Local", Cause = "Not downloaded" }),
            Deliver(Models(false, true, arrived: (long)(Total * 0.365))), Inspect(new { Kind = "Local", Cause = "36%" }),
            Deliver(Models(false, true, failure: LocalModelDownloadFailure.Network)), Inspect(new { Kind = "Local", Cause = "Failed" }),
            Deliver(View(rig, "gemini", false)), Inspect(new { Kind = "Cloud", Cause = "No key" }),
        ], ChipInspection);
        Assert.Empty(Intents(page));
    }

    [Fact]
    public void The_menu_keeps_each_kind_in_its_tag_and_says_an_unready_engine_s_cause_beside_its_name()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var page = Run([.. rig.Sent.Select(Deliver), Deliver(Key(false)), Deliver(Models(false, true, arrived: (long)(Total * 0.365))),
            Deliver(View(rig, "local", false)), Click("engine-chip")]);

        var local = page.TextOf("engine-menu-local");
        Assert.Contains("<span class=\"menu-cause\">36%</span>", local, StringComparison.Ordinal);
        Assert.Contains("<span class=\"tag tag-local\">Local</span>", local, StringComparison.Ordinal);
        var gemini = page.TextOf("engine-menu-gemini");
        Assert.Contains("<span class=\"menu-cause\">No key</span>", gemini, StringComparison.Ordinal);
        Assert.Contains("<span class=\"tag tag-cloud\">Cloud</span>", gemini, StringComparison.Ordinal);
        Assert.DoesNotContain("Not ready", page.TextOf("engine-menu"), StringComparison.Ordinal);
    }

    [Fact]
    public void Removing_files_none_of_which_is_verified_never_asks_about_zero_megabytes()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var page = Run([.. rig.Sent.Select(Deliver), Deliver(Models(false, true, kept: 0)), Click("nav-engines"), Click("remove-local-models")]);
        Assert.False(page.IsHidden("local-remove-confirm"));
        var question = page.TextOf("local-remove-question");
        Assert.DoesNotContain("0.0 MB", question, StringComparison.Ordinal);
        Assert.StartsWith("Remove the partly downloaded local models?", question, StringComparison.Ordinal);
    }

    [Fact]
    public void Replace_ends_an_open_removal_question()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.PageLoaded();
        var page = Run([.. rig.Sent.Select(Deliver), Deliver(Key(true)), Click("nav-engines"), Click("remove-gemini-key"), Click("replace-gemini-key")]);
        Assert.True(page.IsHidden("gemini-remove-confirm"));
        Assert.False(page.IsHidden("gemini-key-form"));
        Assert.Empty(Intents(page));
    }

    [Fact]
    public void A_key_being_checked_says_so_on_its_button_and_never_after_No_API_key_stored()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.PageLoaded();
        var page = Run([.. rig.Sent.Select(Deliver), Deliver(Key(false)), Click("nav-engines"), TypeIn("gemini-key", Candidate), Click("save-gemini-key")]);
        Assert.Equal("enter-cloud-key", (string?)Assert.Single(Intents(page))["name"]);
        Assert.Equal("Checking with Google…", page.TextOf("save-gemini-key"));
        Assert.True(page.IsDisabled("save-gemini-key"));
        Assert.Equal("No API key stored.", page.TextOf("gemini-key-status"));
    }

    [Fact]
    public void An_unchecked_stored_key_offers_Check_again_which_sends_no_key()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.PageLoaded();
        Assert.True(Run([.. rig.Sent.Select(Deliver), Deliver(Key(true)), Click("nav-engines")]).IsHidden("check-gemini-key"));

        var page = Run([.. rig.Sent.Select(Deliver), Deliver(Key(true, isChecked: false)), Click("nav-engines"), Click("check-gemini-key")]);
        var intent = Assert.Single(Intents(page));
        Assert.Equal("check-cloud-key", (string?)intent["name"]);
        // Only the engine whose key it is: the page never sends a stored key back (G3).
        Assert.Equal("""{"engine":"gemini"}""", intent["arguments"]!.ToJsonString());
        Assert.Equal("Checking with Google…", page.TextOf("check-gemini-key"));
        Assert.True(page.IsDisabled("check-gemini-key"));
        Assert.True(page.IsHidden("gemini-key-form"));
        Assert.Equal("Google could not confirm this key", page.TextOf("gemini-key-status"));
    }

    [Fact]
    public void The_switch_hint_stands_only_under_the_ready_engine_that_is_not_selected()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.PageLoaded();
        var both = Run([.. rig.Sent.Select(Deliver), Deliver(Key(true)), Deliver(Models(true, true)), Deliver(View(rig, "local", true)), Click("nav-engines")]);
        Assert.True(both.IsHidden("local-engine-switch-hint"));
        Assert.False(both.IsHidden("gemini-engine-switch-hint"));
        Assert.Contains("clears conversation memory", both.TextOf("gemini-engine-switch-hint"), StringComparison.Ordinal);
        Assert.DoesNotContain("Changing engines", both.Dom, StringComparison.Ordinal);

        var one = Run([.. rig.Sent.Select(Deliver), Deliver(Key(false)), Deliver(Models(true, true)), Deliver(View(rig, "local", true)), Click("nav-engines")]);
        Assert.True(one.IsHidden("local-engine-switch-hint"));
        Assert.True(one.IsHidden("gemini-engine-switch-hint"));
    }
}
