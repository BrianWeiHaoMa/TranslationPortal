using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Start;

public sealed class GeminiRegistrationTests
{
    private const string Candidate = "synthetic-registered-key-A1B2";
    private const string Replacement = "synthetic-registered-key-C3D4";
    private const string RemoveKey = """{"type":"intent","id":75,"name":"remove-cloud-key","arguments":{"engine":"gemini"}}""";
    private static readonly TimeSpan WaitLimit = EventWait.Limit;

    [Fact]
    public void A_checked_replacement_keeps_a_ready_Local_and_a_failed_retry_never_rechecks_or_sends()
    {
        using var folder = new ScratchFolder();
        var path = folder.File("gemini.key");
        byte[] saved = [0xA5, 0];
        File.WriteAllBytes(path, saved);
        var protection = new KeyProtection();
        var checks = 0;
        using var rig = new AppRig(storage: folder, local: new ScriptedEngine(EngineName.Local),
            openProductionKeys: root => CloudKeys.Open(root, GeminiProvider.Keys, (_, _) =>
            {
                Interlocked.Increment(ref checks);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }, protection));
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageSays("""{"type":"intent","id":80,"name":"retry-cloud-key","arguments":{"engine":"gemini"}}""");
        Assert.False((bool)LastKeyState(rig)["feedback"]!["accepted"]!);
        Assert.Equal(2, protection.Reads);
        rig.PageSays("""{"type":"intent","id":81,"name":"check-cloud-key","arguments":{"engine":"gemini"}}""");
        Assert.False((bool)LastKeyState(rig)["feedback"]!["accepted"]!);
        Assert.Equal(0, checks);
        Assert.Equal(saved, File.ReadAllBytes(path));
        protection.Fails = false;
        var intent = JsonNode.Parse(AppRig.EnterGeminiKey(82, Replacement))!.AsObject();
        intent["name"] = "replace-cloud-key";
        rig.PageSays(intent.ToJsonString());
        Assert.True((bool)LastKeyState(rig)["checked"]!);
        Assert.Equal(1, checks);
        Assert.Equal(EngineName.Local, rig.Settings.Current.Engine);
        Assert.Equal("local", (string?)rig.View["engine"]!["name"]);
        Assert.Equal(new byte[] { 0xA5, 1 }, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unreadable_storage_allows_Local_translation_and_preserves_an_unavailable_Gemini_choice(bool locked)
    {
        using var folder = new ScratchFolder();
        var path = folder.File("gemini.key");
        byte[] damaged = [1, 2, 3];
        File.WriteAllBytes(path, damaged);
        using var held = locked ? File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None) : null;
        var requests = 0;
        CloudKeys Open(string root) => GeminiKeys.Open(root, (_, _) =>
        {
            Interlocked.Increment(ref requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using (var local = new AppRig(storage: folder, openProductionKeys: Open, local: new ScriptedEngine(EngineName.Local))
        {
            AcknowledgeEachEntry = true,
        })
        {
            local.MakeEverythingPresent();
            local.PageLoaded();
            Assert.True((bool)LastKeyState(local)["unreadable"]!);
            Assert.True((bool)local.PageAsks("translating", 71)["accepted"]!);
            local.Hold();
            local.Steps.EndRecognize("こんにちは");
            local.Steps.EndTranslate("Hello");
            local.Steps.EndSynthesize();
            local.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal("voiced", (string?)local.EntriesSent[^1]["outcome"]);
            Assert.True(local.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            local.WaitForView(IsGemini);
        }

        using var reopened = new AppRig(storage: folder, openProductionKeys: Open);
        reopened.PageLoaded();
        Assert.False((bool)reopened.PageAsks("translating", 72)["accepted"]!);
        reopened.PageSays(AppRig.EnterGeminiKey(73, Candidate));
        reopened.PageLoaded();
        Assert.True(IsGemini(reopened.View));
        Assert.Equal(EngineName.Gemini, reopened.Settings.Current.Engine);
        Assert.True((bool)LastKeyState(reopened)["unreadable"]!);
        Assert.False((bool)LastKeyState(reopened)["stored"]!);
        Assert.Null(LastKeyState(reopened)["lastFour"]);
        Assert.Contains("can't read", (string?)reopened.View["engine"]!["unreadyReason"], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Retry", reopened.View["outgoing"]!["setback"]!.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(reopened.Sent, message => message.Contains(Candidate, StringComparison.Ordinal));
        Assert.Equal(0, requests);
        held?.Dispose();
        Assert.Equal(damaged, File.ReadAllBytes(path));
    }

    [Fact]
    public void The_production_registration_checks_an_explicit_entry_and_reopens_a_saved_unready_choice()
    {
        using var folder = new ScratchFolder();
        var checks = 0;
        CloudKeys Open(string path) => GeminiKeys.Open(path, async (request, cancel) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models", request.RequestUri!.AbsoluteUri);
            Assert.Equal(Candidate, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            Assert.Empty(await request.Content!.ReadAsByteArrayAsync(cancel));
            Interlocked.Increment(ref checks);
            return new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("""{"error":{"message":"API key not valid. Please pass a valid API key."}}"""),
            };
        });

        using (var first = new AppRig(storage: folder, openProductionKeys: Open))
        {
            first.MakeEverythingPresent();
            first.PageLoaded();
            // Gemini chosen without a key, as an imported file leaves it: the page cannot choose it unready.
            Assert.True(first.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            first.WaitForView(IsGemini);
            first.PageLoaded();
            Assert.Equal(0, checks);

            first.PageSays(AppRig.EnterGeminiKey(72, Candidate));
            Assert.Contains("Google rejected", LastKeyState(first)["feedback"]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
            Assert.False(LastKeyState(first)["stored"]!.GetValue<bool>());
            Assert.Equal(1, checks);
        }

        using var reopened = new AppRig(storage: folder, openProductionKeys: Open);
        reopened.PageLoaded();
        Assert.True(IsGemini(reopened.View));
        Assert.Equal("off", reopened.Mode);
        Assert.False((bool)reopened.PageAsks("translating", 73)["accepted"]!);
        Assert.Contains("Enter an API key", reopened.View["outgoing"]!["setback"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Candidate, File.ReadAllText(folder.File(SettingsStore.FileName)), StringComparison.Ordinal);
        Assert.DoesNotContain(reopened.Sent, message => message.Contains(Candidate, StringComparison.Ordinal));
        Assert.Equal(1, checks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Closing_stops_pass_through_while_a_key_check_is_outstanding(bool keySaved)
    {
        var engine = new ScriptedGeminiEngine();
        var checking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reply = new TaskCompletionSource<GeminiKeyEntryResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.Check = _ =>
        {
            checking.SetResult();
            return reply.Task;
        };

        using var rig = new AppRig(gemini: engine);
        var mic = rig.MakeEverythingPresent();
        rig.Local.SetReady(false);
        mic.Sound = _ => 0.25f;
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("pass-through", 71)["accepted"]!);
        rig.Advance(TimeSpan.FromMilliseconds(200));
        var output = rig.Cable!.Stream!;
        Assert.True(output.IsRunning);
        Assert.NotEmpty(rig.ClipFrames());

        Task? shutdown = null;
        try
        {
            rig.WindowThread.Run(() => rig.Host.Receive(AppRig.EnterGeminiKey(72, Candidate)));
            await checking.Task.WaitAsync(WaitLimit);
            rig.WindowThread.Run(rig.Host.DisconnectPage);
            shutdown = Task.Run(rig.Parts.Shutdown);
            Assert.True(SpinWait.SpinUntil(() => !output.IsRunning, WaitLimit), "Pass-through still ran while the app waited for the key check.");
        }
        finally
        {
            reply.TrySetResult(keySaved
                ? new(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved)
                : new(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged));
            if (shutdown is not null)
            {
                await shutdown.WaitAsync(WaitLimit);
            }
        }

        Assert.Equal(keySaved ? EngineName.Gemini : EngineName.Local, SettingsStore.Open(rig.Settings.Folder).Current.Engine);
    }

    [CurrentUserDpapiFact]
    public void The_production_engine_uses_the_same_protected_key_for_readiness_and_stamped_speech()
    {
        using var folder = new ScratchFolder();
        var provider = new UnsentGemini();
        using (var first = new AppRig(storage: folder, openProductionKeys: provider.Open))
        {
            first.MakeEverythingPresent();
            first.PageLoaded();
            first.PageSays(AppRig.EnterGeminiKey(70, Candidate));
            Assert.True(LastKeyState(first)["checked"]!.GetValue<bool>());
            first.PageChoosesEngine(EngineName.Gemini, 71);
            first.WaitForView(IsGemini);
            Assert.DoesNotContain("engine-not-ready", first.View["outgoing"]!["translatingLacks"]!.ToJsonString(), StringComparison.Ordinal);

            using (first.DenyCreatingSettingsFiles())
            {
                first.PageSays(AppRig.EnterGeminiKey(72, Replacement));
            }
            Assert.Equal("A1B2", (string?)LastKeyState(first)["lastFour"]);
            Assert.Contains("could not be saved", (string?)LastKeyState(first)["feedback"]!["text"], StringComparison.Ordinal);
            Assert.Equal(2, provider.Checks);
        }

        using (var reopened = new AppRig(storage: folder, openProductionKeys: provider.Open))
        {
            var mic = reopened.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName);
            mic.Sound = _ => 0.25f;
            reopened.PageLoaded();
            Assert.True(IsGemini(reopened.View));
            Assert.Equal("off", reopened.Mode);
            Assert.Equal("A1B2", (string?)LastKeyState(reopened)["lastFour"]);
            Assert.True(LastKeyState(reopened)["checked"]!.GetValue<bool>());
            Assert.True((bool)reopened.PageAsks("translating", 74)["accepted"]!);
            reopened.Hold();
            Assert.True(SpinWait.SpinUntil(
                () => reopened.EntriesSent.LastOrDefault()?["outcome"]?.GetValue<string>() == "failed", WaitLimit));
            Assert.Equal("provider unreachable", (string?)reopened.Entry(1)["failure"]!["cause"]);
            Assert.Equal(["recognize ja-JP", "translate ja to en", "synthesize Kore en-US"], provider.Speech);
            Assert.Empty(reopened.ClipFrames());

            reopened.PageSays(RemoveKey);
            Assert.Equal("off", reopened.Mode);
            Assert.True(IsGemini(reopened.View));
            Assert.False(LastKeyState(reopened)["stored"]!.GetValue<bool>());
        }

        using var withoutKey = new AppRig(storage: folder, openProductionKeys: provider.Open);
        withoutKey.PageLoaded();
        Assert.True(IsGemini(withoutKey.View));
        Assert.False(LastKeyState(withoutKey)["stored"]!.GetValue<bool>());
        Assert.False((bool)withoutKey.PageAsks("translating", 76)["accepted"]!);
        Assert.Contains("Enter an API key", withoutKey.View["outgoing"]!["setback"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(2, provider.Checks);
    }

    private static bool IsGemini(JsonObject view) =>
        (string?)view["engine"]!["name"] == "gemini" && (bool?)view["engine"]!["isLocal"] == false;

    private static JsonObject LastKeyState(AppRig rig) => rig.Sent.Select(message => JsonNode.Parse(message)!.AsObject())
        .Last(message => (string?)message["type"] == EngineMessages.CloudKeyType);

    private sealed class UnsentGemini
    {
        private readonly ConcurrentQueue<string> speech = new();
        private int checks;

        public int Checks => Volatile.Read(ref checks);
        public string[] Speech => speech.ToArray();

        public CloudKeys Open(string folder) => GeminiKeys.Open(folder, Reply);

        private async Task<HttpResponseMessage> Reply(HttpRequestMessage request, CancellationToken cancel)
        {
            if (request.Method == HttpMethod.Get)
            {
                Interlocked.Increment(ref checks);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            Assert.Equal(Candidate, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancel))!;
            if ((string?)body["model"] == "gemini-transcribe-1")
            {
                speech.Enqueue($"recognize {body["generation_config"]!["transcription_config"]!["language_codes"]![0]}");
                return TextReply("ドア");
            }
            if ((string?)body["model"] == "gemini-3.5-flash-lite")
            {
                var prompt = JsonNode.Parse(body["input"]!.GetValue<string>())!;
                speech.Enqueue($"translate {prompt["source_language"]} to {prompt["target_language"]}");
                return TextReply("The door.");
            }

            var voice = body["generation_config"]!["speech_config"]![0]!;
            speech.Enqueue($"synthesize {voice["voice"]} {voice["language"]}");
            throw new HttpRequestException("Synthetic connection failure.");
        }

        private static HttpResponseMessage TextReply(string text) => new(HttpStatusCode.OK)
        {
            Content = new StringContent($$"""
                {"status":"completed","steps":[{"type":"model_output","content":[{"type":"text","text":"{{text}}"}]}]}
                """),
        };
    }
}
