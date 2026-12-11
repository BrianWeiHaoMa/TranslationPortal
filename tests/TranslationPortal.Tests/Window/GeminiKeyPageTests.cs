using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

public sealed class GeminiKeyPageTests
{
    private static readonly TimeSpan WaitLimit = EventWait.Limit;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private const string Candidate = "synthetic-key-only-for-tests-ABC1";
    private const string Replacement = "synthetic-replacement-only-for-tests-DEF2";
    private const string KeyField = "gemini-key";
    private const string Submit = "save-gemini-key";
    private const string OpenEngines = "nav-engines";

    // A refusal is said in the Gemini card; an accepted key, an unchecked one included, confirms in a toast while the
    // card's status line says it is unchecked ("status inside the card it belongs to", confirmations as short-lived toasts).
    [Theory]
    [InlineData(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged, "Google rejected", true, "Checked with Google", "ABC1")]
    [InlineData(GeminiKeyCheckResult.Accepted, GeminiKeyChange.SaveFailed, "could not be saved", true, "Checked with Google", "ABC1")]
    [InlineData(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved, "saved as unchecked", false, "Google could not confirm this key", "DEF2")]
    public void An_explicit_submit_clears_the_input_and_reports_the_verdict_and_the_stored_key_separately(
        GeminiKeyCheckResult check, GeminiKeyChange change, string outcome, bool refused, string mark, string suffix)
    {
        var engine = new ScriptedGeminiEngine();
        using var rig = new AppRig(gemini: engine);
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        var settingsBefore = File.ReadAllBytes(Path.Combine(rig.Settings.Folder, SettingsStore.FileName));
        rig.PageSays(AppRig.EnterGeminiKey(40, Candidate));
        var checkedKey = Run([.. rig.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")]);
        Assert.Equal("Checked with Google", checkedKey.TextOf("gemini-key-status"));
        Assert.Equal("ABC1", checkedKey.TextOf("gemini-key-mask"));

        var checks = new ConcurrentQueue<string>();
        engine.Check = input =>
        {
            checks.Enqueue(input);
            return Task.FromResult(new GeminiKeyEntryResult(check, change));
        };

        var before = rig.Sent.Count;
        PageStep[] open = [InstallPageTimers(), .. rig.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Click("replace-gemini-key")];
        var abandoned = Run([.. open, TypeIn(KeyField, Replacement), Click("nav-session"), Click(OpenEngines), Click("gemini-engine-row"), Click(Submit)]);
        Assert.Empty(Intents(abandoned));
        Assert.Empty(abandoned.FieldValues[KeyField]);

        PageStep[] submit = [.. open, TypeIn(KeyField, Replacement), Click(Submit), Click(Submit)];
        var posted = Run(submit);
        Assert.Empty(posted.FieldValues[KeyField]);
        var intended = Assert.Single(Intents(posted));
        Assert.Equal("enter-cloud-key", (string?)intended["name"]);
        Assert.Equal(Replacement, (string?)intended["arguments"]?["key"]);
        rig.PageSays(intended.ToJsonString());

        var page = Run([.. submit, Click("nav-session"), .. rig.Sent.Skip(before).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")]);
        if (refused)
        {
            Assert.True(page.IsShown("gemini-key-feedback"));
            Assert.Contains(outcome, page.TextOf("gemini-key-feedback"), StringComparison.Ordinal);
            Assert.Empty(ToastsShown(page));
        }
        else
        {
            Assert.True(page.IsHidden("gemini-key-feedback"));
            Assert.Contains(outcome, Assert.Single(ToastsShown(page)), StringComparison.Ordinal);
        }

        Assert.Equal(mark, page.TextOf("gemini-key-status"));
        Assert.Equal(suffix, page.TextOf("gemini-key-mask"));
        Assert.Empty(page.FieldValues[KeyField]);
        Assert.Single(Intents(page));
        Assert.Equal(Replacement, Assert.Single(checks));
        AssertNoKey(rig, page, Candidate, Replacement);

        var after = rig.Sent.Count;
        rig.PageFails();
        rig.PageLoaded();
        var recovered = Run([InstallPageTimers(), .. rig.Sent.Skip(after).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Click(Submit)]);
        if (refused)
        {
            Assert.Contains(outcome, recovered.TextOf("gemini-key-feedback"), StringComparison.Ordinal);
        }
        else
        {
            Assert.True(recovered.IsHidden("gemini-key-feedback"));
        }

        Assert.Empty(ToastsShown(recovered));
        Assert.Equal(mark, recovered.TextOf("gemini-key-status"));
        Assert.Equal(suffix, recovered.TextOf("gemini-key-mask"));
        Assert.Empty(recovered.FieldValues[KeyField]);
        Assert.Empty(Intents(recovered));
        Assert.Single(checks);
        AssertNoKey(rig, recovered, Candidate, Replacement);
        Assert.Equal(settingsBefore, File.ReadAllBytes(Path.Combine(rig.Settings.Folder, SettingsStore.FileName)));
    }

    [Fact]
    public async Task A_pending_key_check_leaves_playback_and_saves_live_and_its_result_survives_recovery()
    {
        var engine = new ScriptedGeminiEngine();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var windowReturned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var allowCheckToReturn = new ManualResetEventSlim();
        var reply = new TaskCompletionSource<GeminiKeyEntryResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.Check = _ =>
        {
            entered.SetResult();
            allowCheckToReturn.Wait();
            return reply.Task;
        };
        using var rig = new AppRig(gemini: engine);
        rig.MakeEverythingPresent();
        rig.Edge.AddMicrophone("denied-mic", "Another microphone");
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.PageLoaded();

        try
        {
            rig.WindowThread.Post(() =>
            {
                rig.Host.Receive(AppRig.EnterGeminiKey(40, Candidate));
                windowReturned.SetResult();
            });
            await entered.Task.WaitAsync(WaitLimit);
            await windowReturned.Task.WaitAsync(WaitLimit);
            rig.Tap(KeyboardKey.F9);
            rig.Hold();
            rig.Steps.EndRecognize("First speech");
            rig.Steps.EndTranslate("The call hears this.");
            rig.Steps.EndSynthesize();
            rig.Advance(Second);
            Assert.Empty(rig.ClipFrames());

            var engines = Run([.. rig.Sent.Where(IsNotEntry).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Deliver(rig.EntriesSent.Last().ToJsonString())]);
            Assert.True(engines.IsShown("engines-view"));
            Assert.True(engines.IsShown("outgoing-now"));
            Assert.Contains("your own voice", engines.TextOf("outgoing-now"), StringComparison.Ordinal);
            Assert.True(engines.IsShown("engine-name"));
            Assert.Equal("Local", engines.TextOf("engine-kind"));
            var acknowledgment = Assert.Single(engines.Posted, message => message.Contains("\"acknowledged\"", StringComparison.Ordinal));
            Assert.Contains("The call hears this.", engines.ShownWhenPosted[engines.Posted.ToList().IndexOf(acknowledgment)], StringComparison.Ordinal);
            rig.PageSays(acknowledgment);
            rig.Advance(Second);
            Assert.NotEmpty(rig.ClipFrames());

            using (rig.DenyCreatingSettingsFiles())
            {
                rig.PageSays("""
                    {"type":"intent","id":41,"name":"choose-microphone","arguments":{"endpointId":"denied-mic"}}
                    """);
            }

            rig.PageFails();
            var replayAt = rig.Sent.Count;
            rig.PageLoaded();
            var pending = Run([.. rig.Sent.Skip(replayAt).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Click(Submit)]);
            Assert.True(pending.IsDisabled(KeyField));
            Assert.Empty(Intents(pending));

            allowCheckToReturn.Set();
            reply.SetResult(new(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged));
            Assert.True(SpinWait.SpinUntil(
                () => rig.Sent.Skip(replayAt).Any(text => text.Contains("Google rejected", StringComparison.Ordinal)), WaitLimit));
            rig.Settle();
            var page = Run([.. rig.Sent.Skip(replayAt).Select(Deliver), Click(OpenEngines), Click("gemini-engine-row")]);
            Assert.Contains("Google rejected", page.TextOf("gemini-key-feedback"), StringComparison.Ordinal);
            Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);
            Assert.False(page.IsDisabled(KeyField));
            // The reloaded page saw the check running, so the rejection leaves the form open beside its reason.
            Assert.False(page.IsHidden("gemini-key-form"));
            Assert.Empty(Intents(page));
            Assert.DoesNotContain(rig.Sent.Skip(replayAt), text => (string?)JsonNode.Parse(text)?["type"] == "answer");
            AssertNoKey(rig, page, Candidate);
        }
        finally
        {
            allowCheckToReturn.Set();
            reply.TrySetResult(new(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged));
        }
    }

    [Fact]
    public void Removing_the_only_key_turns_cloud_translation_off_and_discards_its_queued_speech()
    {
        var engine = new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved)),
        };
        using var rig = new AppRig(gemini: engine);
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(40, Candidate));
        rig.PageChoosesEngine(EngineName.Gemini, 41);
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        rig.Hold();
        rig.Steps.FailStep<RecognizeGiven>(FailureCause.ProviderUnreachable, "Gemini could not be reached.");
        rig.Advance(Second);
        Assert.Equal("failed", (string?)rig.Entry(1)["outcome"]);
        Assert.Equal("provider unreachable", (string?)rig.Entry(1)["failure"]?["cause"]);
        Assert.Single(engine.Steps);
        Assert.Empty(rig.ClipFrames());
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);

        rig.Hold();
        rig.Steps.EndRecognize("More speech");
        rig.Steps.EndTranslate("The next translation.");
        rig.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, 2 * Second, 24_000), 24_000));
        rig.Acknowledge(2);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.NotEmpty(rig.ClipFrames());
        rig.Hold();
        var abandoned = (ScriptedStep<string>)rig.Steps.OpenStep<RecognizeGiven>();

        var before = rig.Sent.Count;
        PageStep[] remove = [.. rig.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Click("remove-gemini-key"), Click("confirm-remove-gemini-key")];
        var asked = Assert.Single(Intents(Run(remove)));
        Assert.Equal("remove-cloud-key", (string?)asked["name"]);
        // Only the engine whose key it is: the page never sends a stored key back (G3).
        Assert.Equal("""{"engine":"gemini"}""", asked["arguments"]!.ToJsonString());
        var headphonesAtRemoval = headphones.HandedToEveryStream.Length;
        rig.PageSays(asked.ToJsonString());
        Assert.Equal("off", rig.Mode);
        Assert.Equal(EngineName.Gemini, rig.Settings.Current.Engine);
        Assert.True(abandoned.IsAbandoned);
        abandoned.Succeed("Late speech");
        var cableAtRemoval = rig.Cable!.HandedToEveryStream.Length;
        rig.Advance(Second);
        Assert.All(rig.Cable.HandedToEveryStream[cableAtRemoval..], value => Assert.Equal(0, value));
        Assert.Contains(headphones.HandedToEveryStream[headphonesAtRemoval..], sample => sample != 0);
        Assert.Equal("cut-short", (string?)rig.Entry(2)["outcome"]);
        Assert.Equal("not-voiced", (string?)rig.Entry(3)["outcome"]);
        Assert.Null(rig.Entry(3)["recognized"]);

        var page = Run([.. remove, .. rig.Sent.Skip(before).Select(Deliver)]);
        Assert.Equal("Gemini", page.TextOf("engine-name"));
        Assert.Equal("No API key stored.", page.TextOf("gemini-key-status"));
        Assert.Contains("Enter an API key", page.TextOf("refusal-items"), StringComparison.Ordinal);
        Assert.False((bool)rig.PageAsks("translating", 42)["accepted"]!);

        rig.PageSays(AppRig.EnterGeminiKey(43, Replacement));
        Assert.Equal("off", rig.Mode);
    }

    [Fact]
    public void The_key_field_remains_reachable_in_a_short_view_with_multiple_refusals()
    {
        var engine = new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged)),
        };
        using var rig = new AppRig(withCable: false, gemini: engine);
        rig.Edge.AddMicrophone("denied-mic", "Another microphone");
        // Gemini stays chosen without a key, as an imported file can leave it; the page cannot choose it unready.
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(40, Candidate));
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        using (rig.DenyCreatingSettingsFiles())
        {
            rig.PageSays("""
                {"type":"intent","id":42,"name":"choose-microphone","arguments":{"endpointId":"denied-mic"}}
                """);
        }
        Assert.False((bool)rig.PageAsks("translating", 43)["accepted"]!);

        var page = RunAtSize(800, 320, [.. rig.Sent.Select(Deliver), Click(OpenEngines), Click("gemini-engine-row"), Reveal(KeyField)]);
        Assert.False(page.IsDisabled(KeyField));
    }

    private static bool IsNotEntry(string text) => (string?)JsonNode.Parse(text)?["type"] != "entry";

    private static JsonObject[] Intents(PageRun page) => page.Posted.Select(text => JsonNode.Parse(text)!.AsObject())
        .Where(message => (string?)message["type"] == "intent").ToArray();

    private static void AssertNoKey(AppRig rig, PageRun page, params string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            Assert.DoesNotContain(candidate, page.Dom, StringComparison.Ordinal);
            Assert.DoesNotContain(rig.Sent, text => text.Contains(candidate, StringComparison.Ordinal));
            Assert.DoesNotContain(candidate, File.ReadAllText(Path.Combine(rig.Settings.Folder, SettingsStore.FileName)), StringComparison.Ordinal);
        }
    }
}
