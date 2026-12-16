using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

public sealed partial class LocalEngineTests
{
    [Theory]
    [InlineData("window")]
    [InlineData("hotkey")]
    [InlineData("two taps")]
    public async Task Cancelling_a_queued_outgoing_utterance_while_incoming_runs_past_grace_voices_incoming_without_restarting_the_host(string cancelBy)
    {
        using var local = new RealLocalEngine();
        var engine = new RealHostWithSynthesizedVoice(local.Engine);
        using var rig = new DirectionsRig(localEngine: engine) { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var (callApp, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        var hostBefore = RealLocalEngine.OneHost();
        var idle = RealLocalEngine.ComputedBy(hostBefore);

        callApp.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(16_000), .. new float[16_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1_500));
        await engine.IncomingRecognizeStarted.WaitAsync(Generous);
        RealLocalEngine.WaitUntilComputing(hostBefore, idle);

        var readBeforeOutgoing = RealLocalEngine.ReadBy(hostBefore);
        if (cancelBy == "two taps")
        {
            rig.Press(HotkeyAction.PushToTalk);
            microphone.Feed(SpeechSamples.Vowels(16_000));
            rig.Advance(TimeSpan.FromMilliseconds(1_000));
            rig.Release(HotkeyAction.PushToTalk);
        }
        else
        {
            Assert.True(rig.Ask(new Intent("say-text", new Dictionary<string, string> { ["text"] = "待って" })).Accepted);
        }

        await engine.OutgoingQueued.WaitAsync(Generous);
        RealLocalEngine.WaitUntilRead(hostBefore, readBeforeOutgoing);

        if (cancelBy == "window")
        {
            Assert.True(rig.Ask(Intent.Cancel()).Accepted);
        }
        else if (cancelBy == "hotkey")
        {
            rig.Cancel();
        }
        else
        {
            for (var tap = 0; tap < 2; tap++)
            {
                rig.Press(HotkeyAction.PushToTalk);
                rig.Advance(TimeSpan.FromMilliseconds(100));
                rig.Release(HotkeyAction.PushToTalk);
                rig.Advance(TimeSpan.FromMilliseconds(100));
            }
        }

        await engine.IncomingStepsEnded.WaitAsync(Generous);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal([hostBefore], RealLocalEngine.Hosts());
        Assert.True(rig.View.Incoming.On);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.Empty(rig.ClipFrames());
        if (cancelBy == "two taps")
        {
            Assert.Contains(2, rig.Withdrawn);
        }
        else
        {
            Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
            Assert.Equal(NotVoicedReason.Cancelled, rig.Entry(2).WhyNotVoiced);
        }
    }

    /// <summary>
    /// Runs every recognition and translation step on the real local engine and its real host process while supplying a
    /// short synthesized clip, since Kokoro's model file is outside the model-free suite (R8).
    /// </summary>
    private sealed class RealHostWithSynthesizedVoice(LocalEngine inner) : IEngine
    {
        private readonly TaskCompletionSource incomingRecognizeStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource outgoingQueued = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource incomingStepsEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task IncomingRecognizeStarted => incomingRecognizeStarted.Task;

        public Task OutgoingQueued => outgoingQueued.Task;

        public Task IncomingStepsEnded => incomingStepsEnded.Task;

        public EngineName Name => inner.Name;

        public bool IsReady => inner.IsReady;

        public event Action? ReadinessChanged
        {
            add => inner.ReadinessChanged += value;
            remove => inner.ReadinessChanged -= value;
        }

        public IReadOnlySet<Language> Languages => inner.Languages;

        public IReadOnlyList<string> Voices(Language language) => inner.Voices(language);

        public string DefaultVoice(Language language) => inner.DefaultVoice(language);

        public Task<StepFailure?> Prepare(CancellationToken abandon) => inner.Prepare(abandon);

        public async Task<StepResult<string>> Recognize(float[] samples, Language language, CancellationToken abandon)
        {
            if (language == Language.English)
            {
                incomingRecognizeStarted.TrySetResult();
                var result = await inner.Recognize(RealLocalEngine.Noise(60), language, abandon).ConfigureAwait(false);
                if (result.Failure is { } failure && failure.Cause != FailureCause.NoSpeech)
                {
                    incomingStepsEnded.TrySetResult();
                    return result;
                }

                return StepResult<string>.Done("Nice, let's push now.");
            }

            outgoingQueued.TrySetResult();
            return await inner.Recognize(new float[16_000], language, abandon).ConfigureAwait(false);
        }

        public async Task<StepResult<string>> Translate(
            string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon)
        {
            if (from == Language.Japanese)
            {
                outgoingQueued.TrySetResult();
                return await inner.Translate(text, from, to, context, conversation, abandon).ConfigureAwait(false);
            }

            var result = await inner.Translate(text, from, to, context, conversation, abandon).ConfigureAwait(false);
            if (result.Failure is { } failure && (failure == StepFailure.EngineStopped || failure == LocalEngineHost.CouldNotLoad || failure == LocalEngineHost.CouldNotStart))
            {
                incomingStepsEnded.TrySetResult();
                return result;
            }

            return StepResult<string>.Done("ナイス、今行こう。");
        }

        public Task<StepResult<SynthesizedClip>> Synthesize(
            string text, Language language, string voice, CancellationToken abandon, string style = "", VoiceSpeed speed = VoiceSpeed.Normal)
        {
            incomingStepsEnded.TrySetResult();
            return Task.FromResult(StepResult<SynthesizedClip>.Done(DirectionsRig.ShortClip));
        }
    }
}
