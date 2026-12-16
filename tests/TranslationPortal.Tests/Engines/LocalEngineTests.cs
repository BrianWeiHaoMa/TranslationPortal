using System.Diagnostics;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The local engine over the real engine host process (Composition Engines; the G5, G7 entries; G19, G21; P3), with
/// whisper.cpp's model-format file for tests or a file that is not a model (R8).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed partial class LocalEngineTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Fact]
    public void The_local_engine_offers_kokoros_voices_by_name_with_a_default_among_each_languages_own()
    {
        using var local = new RealLocalEngine();

        Assert.Equal(EngineName.Local, local.Engine.Name);
        Assert.Equal([Language.English, Language.Japanese, Language.MandarinChinese, Language.Spanish], local.Engine.Languages.Order());
        // Kokoro-82M v1.0's voices as its publisher lists them (`VOICES.md`): American and British English, Japanese, Mandarin, Spanish.
        string[] american = ["af_heart", "af_alloy", "af_aoede", "af_bella", "af_jessica", "af_kore", "af_nicole", "af_nova", "af_river", "af_sarah",
            "af_sky", "am_adam", "am_echo", "am_eric", "am_fenrir", "am_liam", "am_michael", "am_onyx", "am_puck", "am_santa"];
        string[] british = ["bf_alice", "bf_emma", "bf_isabella", "bf_lily", "bm_daniel", "bm_fable", "bm_george", "bm_lewis"];
        Assert.Equal([.. american, .. british], local.Engine.Voices(Language.English));
        Assert.Equal(["jf_alpha", "jf_gongitsune", "jf_nezumi", "jf_tebukuro", "jm_kumo"], local.Engine.Voices(Language.Japanese));
        Assert.Equal(["zf_xiaobei", "zf_xiaoni", "zf_xiaoxiao", "zf_xiaoyi", "zm_yunjian", "zm_yunxi", "zm_yunxia", "zm_yunyang"],
            local.Engine.Voices(Language.MandarinChinese));
        Assert.Equal(["ef_dora", "em_alex", "em_santa"], local.Engine.Voices(Language.Spanish));
        Assert.Equal(["af_heart", "jf_alpha", "zf_xiaobei", "ef_dora"], local.Engine.Languages.Order().Select(local.Engine.DefaultVoice));
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task It_is_ready_exactly_while_the_models_are_said_to_be_present()
    {
        using var local = new RealLocalEngine();
        var changes = new List<bool>();
        local.Engine.ReadinessChanged += () =>
        {
            lock (changes)
            {
                changes.Add(local.Engine.IsReady);
            }
        };
        Assert.True(local.Engine.IsReady);

        int Told()
        {
            lock (changes)
            {
                return changes.Count;
            }
        }

        Assert.True(await local.Models.RemoveAsync());
        Assert.True(SpinWait.SpinUntil(() => Told() == 1, Generous));
        Assert.False(local.Engine.IsReady);
        Assert.True(local.Models.StartDownload());
        Assert.True(SpinWait.SpinUntil(() => Told() == 2, Generous));
        Assert.True(local.Engine.IsReady);

        lock (changes)
        {
            Assert.Equal([false, true], changes);
        }
    }

    [Fact]
    public async Task Without_the_models_preparing_fails_and_starts_no_host()
    {
        using var local = new RealLocalEngine(present: false);

        Assert.False(local.Engine.IsReady);
        Assert.Equal(LocalEngine.NotDownloaded, await local.Engine.Prepare(CancellationToken.None));
        Assert.Equal(LocalEngine.NotDownloaded, (await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None)).Failure);
        Assert.Equal(0, local.Containments);
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task Preparing_loads_the_model_in_one_contained_host_and_silence_is_no_speech()
    {
        using var local = new RealLocalEngine();

        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var host = Assert.Single(RealLocalEngine.Hosts());
        var heard = await local.Engine.Recognize(new float[16_000], Language.Japanese, CancellationToken.None).WaitAsync(Generous);

        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.Equal([host], RealLocalEngine.Hosts());
        Assert.Equal(1, local.Containments);
    }

    [Fact]
    public async Task A_translation_model_that_cannot_load_fails_preparing_and_translating()
    {
        using var local = new RealLocalEngine(translationNotAModel: true);

        var prepared = await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous);
        var translated = await local.Engine.Translate("こんにちは", Language.Japanese, Language.English, "", [], CancellationToken.None)
            .WaitAsync(Generous);

        Assert.Equal(LocalEngineHost.CouldNotLoad, prepared);
        Assert.Equal(FailureCause.EngineError, prepared!.Cause);
        Assert.Equal(LocalEngineHost.CouldNotLoad, translated.Failure);
    }

    [Fact]
    public async Task A_voice_model_that_cannot_load_fails_preparing_and_the_steps_after_it()
    {
        using var local = new RealLocalEngine(voiceNotAModel: true);

        var prepared = await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous);
        var heard = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);

        // The voice model loads in preparing, never at the first voicing (the G5 entry).
        Assert.Equal(LocalEngineHost.CouldNotLoad, prepared);
        Assert.Equal(FailureCause.EngineError, prepared!.Cause);
        Assert.Equal(LocalEngineHost.CouldNotLoad, heard.Failure);
    }

    [Fact]
    public async Task A_translation_too_large_for_the_context_fails_with_its_cause_and_the_host_serves_the_next_step()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var host = RealLocalEngine.OneHost();
        ConversationTurn[] conversation = [new(Direction.Incoming, new string('話', 4_000), null)];

        var refused = await local.Engine.Translate(new string('文', 200), Language.Japanese, Language.English, new string('文', 2_000),
            conversation, CancellationToken.None).WaitAsync(Generous);
        var heard = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);

        Assert.Equal(LocalEngineHost.DoesNotFit, refused.Failure);
        Assert.Equal(FailureCause.EngineError, refused.Failure!.Cause);
        Assert.DoesNotContain("文", refused.Failure.Sentence, StringComparison.Ordinal);
        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        Assert.Equal(host, RealLocalEngine.OneHost());
    }

    [Fact]
    public async Task Without_the_models_translating_fails_and_starts_no_host()
    {
        using var local = new RealLocalEngine(present: false);

        var translated = await local.Engine.Translate("hello", Language.English, Language.Japanese, "", [], CancellationToken.None);

        Assert.Equal(LocalEngine.NotDownloaded, translated.Failure);
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task A_voice_outside_the_languages_own_or_one_the_host_cannot_speak_fails_voicing_and_the_host_serves_the_next_step()
    {
        using var local = new RealLocalEngine(present: false);
        Assert.Equal(LocalEngine.NotDownloaded, (await local.Engine.Synthesize("Hello.", Language.English, "af_heart", CancellationToken.None)).Failure);
        using var ready = new RealLocalEngine();
        Assert.Null(await ready.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var host = RealLocalEngine.OneHost();

        // A name the catalogue lacks, and an English voice asked to speak Japanese.
        var unknown = await ready.Engine.Synthesize("Hello.", Language.English, "af_nobody", CancellationToken.None).WaitAsync(Generous);
        var otherLanguage = await ready.Engine.Synthesize("Hello.", Language.Japanese, "af_heart", CancellationToken.None).WaitAsync(Generous);
        // This rig's host loads no voice model, so a voice the catalogue offers still cannot be spoken.
        var unloaded = await ready.Engine.Synthesize("Hello there, Zorblax.", Language.English, "af_heart", CancellationToken.None).WaitAsync(Generous);
        var heard = await ready.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);

        Assert.All(new[] { unknown, otherLanguage, unloaded }, voiced => Assert.Equal(LocalEngineHost.SynthesisError, voiced.Failure));
        Assert.Equal(FailureCause.EngineError, LocalEngineHost.SynthesisError.Cause);
        Assert.DoesNotContain("Zorblax", LocalEngineHost.SynthesisError.Sentence, StringComparison.Ordinal);
        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        Assert.Equal(host, RealLocalEngine.OneHost());
    }

    // Kokoro takes no delivery: a voice style reaches no host request, so every answer is the one given without it. This
    // rig's host loads no voice model, so the answer compared is the voicing failure.
    [Fact]
    public async Task A_voice_style_changes_nothing_the_local_engine_does()
    {
        using var local = new RealLocalEngine(present: false);
        Assert.Equal(LocalEngine.NotDownloaded,
            (await local.Engine.Synthesize("Hello.", Language.English, "af_heart", CancellationToken.None, style: "casual and laid-back")).Failure);
        using var ready = new RealLocalEngine();
        Assert.Null(await ready.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var host = RealLocalEngine.OneHost();

        var plain = await ready.Engine.Synthesize("Hello there.", Language.English, "af_heart", CancellationToken.None).WaitAsync(Generous);
        var styled = await ready.Engine.Synthesize(
            "Hello there.", Language.English, "af_heart", CancellationToken.None, style: "casual\nand <loud>").WaitAsync(Generous);

        Assert.Equal(plain.Failure, styled.Failure);
        Assert.Equal(host, RealLocalEngine.OneHost());
    }

    [Fact]
    public async Task A_model_that_cannot_load_fails_preparing_and_each_step_none_hangs_and_the_next_step_tries_again()
    {
        using var local = new RealLocalEngine(notAModel: true);

        Assert.Equal(LocalEngineHost.CouldNotLoad, await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);
        var second = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);

        Assert.Equal(LocalEngineHost.CouldNotLoad, first.Failure);
        Assert.Equal(LocalEngineHost.CouldNotLoad, second.Failure);
        Assert.Equal(FailureCause.EngineError, first.Failure!.Cause);
        // A failed load's host does not stay.
        Assert.True(SpinWait.SpinUntil(() => RealLocalEngine.Hosts().Count == 0, Generous));

        // The next step tries again: with a model there now, it loads and is answered.
        File.Copy(RealEngineHost.TestModel, local.Models.RecognitionModelPath!, overwrite: true);
        var third = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);
        Assert.Equal(FailureCause.NoSpeech, third.Failure?.Cause);
    }

    [Fact]
    public async Task A_killed_host_fails_the_step_it_held_and_a_new_host_loaded_at_once_serves_the_next()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();
        var idle = RealLocalEngine.ComputedBy(first);

        var held = local.Engine.Recognize(RealLocalEngine.Noise(600), Language.English, CancellationToken.None);
        RealLocalEngine.WaitUntilComputing(first, idle);
        using (var process = Process.GetProcessById(first))
        {
            process.Kill();
        }

        var failed = await held.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(StepFailure.EngineStopped, failed.Failure);
        // Started without waiting for a step.
        var second = RealLocalEngine.OneHost(not: first);
        var next = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);

        Assert.Equal(FailureCause.NoSpeech, next.Failure?.Cause);
        Assert.Equal([second], RealLocalEngine.Hosts());
        Assert.Equal(1, local.Containments);
    }

    [Fact]
    public async Task An_abandoned_recognition_lets_the_next_one_be_answered_in_about_its_own_time()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        using var abandon = new CancellationTokenSource();

        // Some 40 s of computing here unless it stops.
        var held = local.Engine.Recognize(RealLocalEngine.Noise(600), Language.English, abandon.Token);
        Assert.NotSame(held, await Task.WhenAny(held, Task.Delay(TimeSpan.FromSeconds(1))));
        await abandon.CancelAsync();
        var next = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(FailureCause.NoSpeech, next.Failure?.Cause);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => held);
    }

    [Fact]
    public async Task A_host_that_does_not_stop_an_abandoned_step_in_time_is_replaced_and_its_exit_fails_the_other_steps_it_held()
    {
        using var local = new RealLocalEngine(abandonGrace: TimeSpan.Zero);
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();
        var idle = RealLocalEngine.ComputedBy(first);
        using var abandon = new CancellationTokenSource();

        var held = local.Engine.Recognize(RealLocalEngine.Noise(600), Language.English, abandon.Token);
        RealLocalEngine.WaitUntilComputing(first, idle);
        var read = RealLocalEngine.ReadBy(first);
        // Short, so its request and the abandon both fit the host's input pipe unread and neither write waits on a frozen host.
        var waiting = local.Engine.Recognize(new float[160], Language.English, CancellationToken.None);
        RealLocalEngine.WaitUntilRead(first, read);
        // The real host stops an abandoned step at once when it can; frozen, it certainly does not stop it in time.
        RealLocalEngine.Freeze(first);
        Assert.NotSame(waiting, await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(1))));
        await abandon.CancelAsync();

        // Composition Engines: the host's exit is "a failure of every step it held", and G19 retries nothing.
        Assert.Equal(StepFailure.EngineStopped, (await waiting.WaitAsync(Generous)).Failure);
        Assert.True(RealLocalEngine.Ends(first, EventWait.Limit));
        var second = RealLocalEngine.OneHost(not: first);
        var next = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);
        Assert.Equal(FailureCause.NoSpeech, next.Failure?.Cause);
        Assert.Equal([second], RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task A_host_that_never_answers_its_load_is_ended_by_shutdown_and_preparing_ends()
    {
        // Windows' sort reads standard input to its end before it writes anything: a host that never answers.
        using var local = new RealLocalEngine(hostPath: Path.Combine(Environment.SystemDirectory, "sort.exe"));
        var preparing = local.Engine.Prepare(CancellationToken.None);
        Assert.NotSame(preparing, await Task.WhenAny(preparing, Task.Delay(TimeSpan.FromSeconds(1))));

        local.Engine.Shutdown();

        Assert.Equal(StepFailure.EngineStopped, await preparing.WaitAsync(EventWait.Limit));
    }

    [Fact]
    public async Task Shutdown_ends_the_host_and_none_starts_afterwards()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var host = RealLocalEngine.OneHost();

        local.Engine.Shutdown();

        Assert.True(RealLocalEngine.Ends(host, TimeSpan.Zero));
        Assert.Equal(StepFailure.EngineStopped, await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.Equal(StepFailure.EngineStopped,
            (await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous)).Failure);
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task Containment_runs_before_the_first_host_starts_and_its_failure_fails_preparing()
    {
        var hostsWhenContained = new List<int>();
        using var refused = new RealLocalEngine(contain: () => throw new InvalidOperationException("No job."));
        using var contained = new RealLocalEngine(contain: () => hostsWhenContained.AddRange(RealLocalEngine.Hosts().Append(-1)));

        Assert.Equal(LocalEngineHost.CouldNotStart, await refused.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.Empty(RealLocalEngine.Hosts());
        Assert.Null(await contained.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.Equal([-1], hostsWhenContained);
    }

    [Fact]
    public async Task Removing_ends_a_serving_host_before_deleting_and_starts_none_afterwards()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var host = RealLocalEngine.OneHost();

        Assert.True(await local.Engine.RemoveModelsAsync().WaitAsync(Generous));

        // A serving host that exits is otherwise replaced at once: a removal leaves none, and no file.
        Assert.True(RealLocalEngine.Ends(host, TimeSpan.Zero));
        Assert.Empty(RealLocalEngine.Hosts());
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(local.Models.RecognitionModelPath!)!));
        Assert.False(local.Engine.IsReady);
        Assert.Equal(LocalEngine.NotDownloaded, await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task During_a_refused_removal_steps_fail_with_its_cause_and_no_host_starts_and_the_remaining_files_serve_afterwards()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var host = RealLocalEngine.OneHost();
        StepFailure? preparedDuring = null;
        StepResult<string>? recognizedDuring = null;
        IReadOnlyList<int>? hostsDuring = null;
        // Told the refusal before the removal ends: still inside it.
        local.Models.Changed += state =>
        {
            if (state.Failure is not null)
            {
                preparedDuring = local.Engine.Prepare(CancellationToken.None).GetAwaiter().GetResult();
                recognizedDuring = local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).GetAwaiter().GetResult();
                hostsDuring = RealLocalEngine.Hosts();
            }
        };

        bool removed;
        using (new FileStream(local.Models.RecognitionModelPath!, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (new FileStream(local.Models.TranslationModelPath!, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            removed = await local.Engine.RemoveModelsAsync().WaitAsync(Generous);
        }

        Assert.False(removed);
        Assert.Equal(LocalModels.RemovalRefused, local.Models.State.Failure);
        Assert.True(RealLocalEngine.Ends(host, TimeSpan.Zero));
        Assert.Equal(LocalEngineHost.BeingRemoved, preparedDuring);
        Assert.Equal(LocalEngineHost.BeingRemoved, recognizedDuring?.Failure);
        Assert.Empty(hostsDuring!);

        // Every file remained, so the engine is still ready and a host serves again.
        Assert.True(local.Engine.IsReady);
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        RealLocalEngine.OneHost(not: host);
    }

    [Fact]
    public async Task A_running_step_that_refuses_cancellation_past_a_positive_grace_window_terminates_the_host_and_replaces_it()
    {
        using var local = new RealLocalEngine(abandonGrace: TimeSpan.FromMilliseconds(200));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();
        var idle = RealLocalEngine.ComputedBy(first);
        using var abandon = new CancellationTokenSource();

        var held = local.Engine.Recognize(RealLocalEngine.Noise(600), Language.English, abandon.Token);
        RealLocalEngine.WaitUntilComputing(first, idle);
        RealLocalEngine.Freeze(first);
        await abandon.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => held.WaitAsync(EventWait.Limit));
        Assert.True(RealLocalEngine.Ends(first, EventWait.Limit));
        var replacement = RealLocalEngine.OneHost(not: first);
        var next = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);
        Assert.Equal(FailureCause.NoSpeech, next.Failure?.Cause);
        Assert.Equal([replacement], RealLocalEngine.Hosts());
    }
}
