using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// Local engine host scheduling and answer ordering (Composition Engines, G5, G7, G12, R8):
/// <c>HostSteps</c> dequeues queued work in strict precedence <c>Load</c> &gt; <c>Synthesize</c> &gt; <c>Translate</c>
/// &gt; <c>Recognize</c> with FIFO within each operation and immediate single-answer <c>Abandon</c> of queued steps,
/// and <see cref="LocalEngineHost"/> delivers completed <c>Recognize</c> answers to <see cref="DirectionsThread"/> in
/// host completion order without any timer wait.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class ListeningHostStepsPriorityTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task HostSteps_dequeues_Load_Synthesize_Translate_Recognize_with_FIFO_per_op_and_single_answer_abandon()
    {
        using var steps = new HeldHostStep();
        using var host = new RealEngineHost(EngineHostWire.CpuBuildsOnly);
        var initialLoad = await host.Answer(host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel), Generous);
        Assert.Null(initialLoad.Cause);

        steps.HoldNextRecognition();
        var held = host.Send(EngineHostWire.Recognize, language: "en", samples: RealLocalEngine.Noise(1));
        steps.WaitUntilRunning();

        // Enqueue in deliberately inverted priority order, with two live steps and one abandoned step per operation.
        var rec1 = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        var recAbandoned = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);
        var rec2 = host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]);

        var trans1 = host.Send(new EngineHostRequest(0, EngineHostWire.Translate, Text: "one", From: "ja", To: "en", Context: "", Conversation: []));
        var transAbandoned = host.Send(new EngineHostRequest(0, EngineHostWire.Translate, Text: "drop", From: "ja", To: "en", Context: "", Conversation: []));
        var trans2 = host.Send(new EngineHostRequest(0, EngineHostWire.Translate, Text: "two", From: "ja", To: "en", Context: "", Conversation: []));

        var synth1 = host.Send(LocalEngineHost.SynthesisRequest(0, "one", Language.English, LocalVoices.DefaultOf(Language.English), VoiceSpeed.Normal));
        var synthAbandoned = host.Send(LocalEngineHost.SynthesisRequest(0, "drop", Language.English, LocalVoices.DefaultOf(Language.English), VoiceSpeed.Normal));
        var synth2 = host.Send(LocalEngineHost.SynthesisRequest(0, "two", Language.English, LocalVoices.DefaultOf(Language.English), VoiceSpeed.Normal));

        var load1 = host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel);
        var load2 = host.Send(EngineHostWire.Load, model: RealEngineHost.TestModel);

        steps.WaitUntilQueued(11);
        // Abandon one queued request at each non-load priority, plus duplicate and unknown abandons.
        host.Abandon(recAbandoned);
        steps.WaitUntilAbandoned();
        host.Abandon(transAbandoned);
        steps.WaitUntilAbandoned();
        host.Abandon(synthAbandoned);
        steps.WaitUntilAbandoned();
        host.Abandon(recAbandoned);
        host.Abandon(transAbandoned);
        host.Abandon(999_999);

        // Queued abandons answer immediately while held is still running.
        Assert.Equal(EngineHostWire.Causes.Abandoned, (await host.Answer(recAbandoned, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.Abandoned, (await host.Answer(transAbandoned, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.Abandoned, (await host.Answer(synthAbandoned, Generous)).Cause);
        Assert.False(host.HasAnswered(held), "Queued abandons must answer before the running step finishes.");

        host.Abandon(held);
        steps.WaitUntilAbandoned();
        steps.Release();
        Assert.Equal(EngineHostWire.Causes.Abandoned, (await host.Answer(held, Generous)).Cause);

        // Await every remaining queued step.
        Assert.Null((await host.Answer(load1, Generous)).Cause);
        Assert.Null((await host.Answer(load2, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, (await host.Answer(synth1, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, (await host.Answer(synth2, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, (await host.Answer(trans1, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.StepFailed, (await host.Answer(trans2, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, (await host.Answer(rec1, Generous)).Cause);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, (await host.Answer(rec2, Generous)).Cause);

        // Inspect raw stdout order: each request answered exactly once, queued abandons before held, then strict
        // Load > Synthesize > Translate > Recognize with FIFO within every operation.
        var received = host.ReceivedAnswers;
        var allIds = new[] { recAbandoned, transAbandoned, synthAbandoned, held, load1, load2, synth1, synth2, trans1, trans2, rec1, rec2 };
        foreach (var id in allIds)
        {
            Assert.Single(received, answer => answer.Id == id);
        }

        var indexOf = received
            .Select((answer, index) => (answer.Id, index))
            .ToDictionary(pair => pair.Id, pair => pair.index);

        Assert.True(indexOf[recAbandoned] < indexOf[held]);
        Assert.True(indexOf[transAbandoned] < indexOf[held]);
        Assert.True(indexOf[synthAbandoned] < indexOf[held]);

        var drainedAfterHeld = received
            .Skip(indexOf[held] + 1)
            .Select(answer => answer.Id)
            .ToArray();
        Assert.Equal([load1, load2, synth1, synth2, trans1, trans2, rec1, rec2], drainedAfterHeld);
    }

    [Fact]
    public async Task LocalEngineHost_delivers_earlier_completed_recognize_to_DirectionsThread_before_later_recognize()
    {
        var host = new LocalEngineHost(RealLocalEngine.HostPath, RealEngineHost.TestModel, null, () => { });
        try
        {
            Assert.Null(await host.Prepare(CancellationToken.None));

            using var thread = new DirectionsThread();
            // First recognition is much larger than the second to stress both send-order preservation and answer-delivery
            // ordering onto DirectionsThread's FIFO queue.
            var longerSilent = new float[16_000 * 10];
            var shorterSilent = new float[16_000];

            for (var round = 0; round < 6; round++)
            {
                List<string> observedOrder = [];
                var incoming = host.Recognize(longerSilent, Language.English, CancellationToken.None);
                var outgoing = host.Recognize(shorterSilent, Language.Japanese, CancellationToken.None);

                var incomingPosted = incoming.ContinueWith(
                    _ => thread.Post(() => observedOrder.Add("incoming")),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                var outgoingPosted = outgoing.ContinueWith(
                    _ => thread.Post(() => observedOrder.Add("outgoing")),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);

                var incomingResult = await incoming;
                var outgoingResult = await outgoing;
                await Task.WhenAll(incomingPosted, outgoingPosted);
                await thread.Drained();

                Assert.Equal(FailureCause.NoSpeech, incomingResult.Failure?.Cause);
                Assert.Equal(FailureCause.NoSpeech, outgoingResult.Failure?.Cause);
                Assert.Equal(["incoming", "outgoing"], observedOrder);
            }
        }
        finally
        {
            host.Shutdown();
        }
    }

    [Fact]
    public async Task Failed_request_serialization_does_not_strand_host_asking_count_or_block_reload()
    {
        var host = new LocalEngineHost(RealLocalEngine.HostPath, RealEngineHost.TestModel, null, () => { });
        try
        {
            Assert.Null(await host.Prepare(CancellationToken.None));

            // 31,300,000 samples exceed JsonSerializer's single-string limit in EngineHostWire.Line (ArgumentException).
            await Assert.ThrowsAsync<ArgumentException>(() =>
                host.Recognize(new float[31_300_000], Language.English, CancellationToken.None));

            // Host accounting must stay clean: retargeting and reloading drains cleanly and serves the next step.
            host.Retarget(new HostModels(RealEngineHost.TestModel, RealEngineHost.TestTranslationModel, null));
            Assert.True(host.Reload());
            Assert.Null(await host.Prepare(CancellationToken.None));

            var next = await host.Recognize(new float[16_000], Language.English, CancellationToken.None);
            Assert.Equal(FailureCause.NoSpeech, next.Failure?.Cause);
        }
        finally
        {
            host.Shutdown();
        }
    }
}
