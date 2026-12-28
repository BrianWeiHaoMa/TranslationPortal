using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using TranslationPortal.Engines;
using Whisper.net;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Runs the host's requests one at a time on one thread in strict operation precedence (<c>load</c> &gt; <c>synthesize</c>
/// &gt; <c>translate</c> &gt; <c>recognize</c>, FIFO within each operation) so newly arriving background recognitions
/// never stall in-flight translation or synthesis. An abandon answers a waiting request
/// <see cref="EngineHostWire.Causes.Abandoned"/> at once and skips it on dequeue, or stops the running one, which is then
/// answered <see cref="EngineHostWire.Causes.Abandoned"/> once the model has stopped computing it.
/// </summary>
internal sealed class HostSteps
{
    // In-process observations name only stages. No request data or diagnostics reach the answer channel.
    private static readonly DiagnosticListener Stages = new("TranslationPortal.EngineHost");
    private readonly Action<EngineHostAnswer> answer;
    private readonly Queue<EngineHostRequest>[] buckets = [[], [], [], [], []];
    private readonly HashSet<long> queued = [];
    private readonly HashSet<long> abandoned = [];
    private readonly object gate = new();
    private (long Id, CancellationTokenSource Abandon)? running;
    private WhisperFactory? recognition;
    private SpeechInRecording? speech;
    private HostTranslation? translation;
    private HostVoice? voice;
    private FrontEnds? frontEnds;

    internal HostSteps(Action<EngineHostAnswer> answer)
    {
        this.answer = answer;
        new Thread(Run) { IsBackground = true, Name = "Engine host steps" }.Start();
    }

    internal void Take(EngineHostRequest request)
    {
        EngineHostAnswer? immediate = null;
        string? stage = null;
        lock (gate)
        {
            if (request.Op != EngineHostWire.Abandon)
            {
                queued.Add(request.Id);
                buckets[PriorityOf(request.Op)].Enqueue(request);
                if (running is not null)
                {
                    stage = "QueuedBehindRunning";
                }

                Monitor.Pulse(gate);
            }
            else if (running is { } step && step.Id == request.Id)
            {
                step.Abandon.Cancel();
                stage = "Abandoned";
            }
            else if (queued.Remove(request.Id))
            {
                // Answer a waiting step at once so the caller's abandon grace does not end the host while another
                // direction's step is running; Run skips the queued entry without answering a second time (G12).
                abandoned.Add(request.Id);
                immediate = new(request.Id, Cause: EngineHostWire.Causes.Abandoned);
            }
        }

        if (immediate is not null)
        {
            answer(immediate);
            stage = "Abandoned";
        }

        if (stage is not null)
        {
            Stages.Write(stage, null);
        }
    }

    private static int PriorityOf(string op) => op switch
    {
        EngineHostWire.Load => 0,
        EngineHostWire.Synthesize => 1,
        EngineHostWire.Translate => 2,
        EngineHostWire.Recognize => 3,
        _ => 4,
    };

    private bool TryDequeueNext([NotNullWhen(true)] out EngineHostRequest? request)
    {
        for (var i = 0; i < buckets.Length; i++)
        {
            var bucket = buckets[i];
            while (bucket.Count > 0)
            {
                var candidate = bucket.Dequeue();
                queued.Remove(candidate.Id);
                if (abandoned.Remove(candidate.Id))
                {
                    continue;
                }

                request = candidate;
                return true;
            }
        }

        request = null;
        return false;
    }

    private void Run()
    {
        while (true)
        {
            EngineHostRequest? request = null;
            using var abandon = new CancellationTokenSource();
            lock (gate)
            {
                while (!TryDequeueNext(out request))
                {
                    Monitor.Wait(gate);
                }

                running = (request.Id, abandon);
            }

            var answered = request.Op switch
            {
                EngineHostWire.Load => Load(request),
                EngineHostWire.Recognize => Recognize(request, abandon.Token),
                EngineHostWire.Translate => Translate(request, abandon.Token),
                EngineHostWire.Synthesize => Synthesize(request, abandon.Token),
                _ => new EngineHostAnswer(request.Id, Cause: EngineHostWire.Causes.StepFailed),
            };
            bool wasAbandoned;
            lock (gate)
            {
                running = null;
                wasAbandoned = abandon.IsCancellationRequested;
            }

            // An abandon that arrived while the step was ending still wins: its result, or a model it loaded, is not kept.
            if (wasAbandoned && answered.Cause != EngineHostWire.Causes.Abandoned)
            {
                if (request.Op == EngineHostWire.Load)
                {
                    Unload();
                }

                answered = new(request.Id, Cause: EngineHostWire.Causes.Abandoned);
            }

            answer(answered);
        }
    }

    /// <summary>
    /// Loads the recognition model with the speech detector and, when the request names them, the translation model and the
    /// voice model with its voices and the four languages' front ends; any failing loads none. A success names the build
    /// serving recognition and translation each.
    /// </summary>
    private EngineHostAnswer Load(EngineHostRequest request)
    {
        try
        {
            Unload();
            var recognitionModel = request.RecognitionModel ?? throw new ArgumentException("No recognition model.");
            if (request.RequireCard == true && !HostBuilds.CardFound)
            {
                // Gate on the recognition model file before answering so interruption during a card load is observed,
                // while skipping CPU weight loads in this card-attempt host that the app replaces with a clean CPU host.
                using (new FileInfo(recognitionModel).OpenRead())
                {
                }

                return new(request.Id, Cause: EngineHostWire.Causes.LoadFailed, CardFound: false);
            }

            var loaded = WhisperFactory.FromPath(recognitionModel);
            try
            {
                // Whisper.net 1.9.1 reports a model it could not load only when the first builder is made.
                _ = loaded.CreateBuilder();
            }
            catch
            {
                loaded.Dispose();
                throw;
            }

            recognition = loaded;
            speech = new SpeechInRecording();
            translation = request.TranslationModel is { } model ? HostTranslation.Load(model) : null;
            voice = request.VoiceModel is { } voiceModel ? HostVoice.Load(voiceModel, request.Voices ?? new Dictionary<string, string>()) : null;
            frontEnds = voice is null ? null : FrontEnds.Load();
            return new(
                request.Id, RecognitionBuild: HostBuilds.Recognition(), TranslationBuild: translation is null ? null : HostBuilds.Translation(),
                CardFound: HostBuilds.CardFound);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Unload();
            return new(request.Id, Cause: EngineHostWire.Causes.LoadFailed, CardFound: HostBuilds.CardFound);
        }
    }

    private void Unload()
    {
        recognition?.Dispose();
        recognition = null;
        speech?.Dispose();
        speech = null;
        translation?.Dispose();
        translation = null;
        voice?.Dispose();
        voice = null;
        frontEnds = null;
    }

    /// <summary>
    /// The text spoken in the voice as one whole clip; a language without a front end, a text its front end cannot say, or
    /// a voice not loaded or not of that language, fails the step.
    /// </summary>
    private EngineHostAnswer Synthesize(EngineHostRequest request, CancellationToken abandon)
    {
        if (voice is null || request.Text is null || request.Voice is null || EngineHostWire.SpeedOf(request) is not { } speed)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }

        try
        {
            // Each language's front end turns text into the phonemes the one voice model speaks.
            var phonemes = request.Language is { } language ? frontEnds?.Phonemes(request.Text, language, request.Voice) : null;
            var clip = phonemes is null ? null : voice.Speak(phonemes, request.Voice, speed, abandon);
            return abandon.IsCancellationRequested ? new(request.Id, Cause: EngineHostWire.Causes.Abandoned)
                : clip is null ? new(request.Id, Cause: EngineHostWire.Causes.StepFailed)
                : new(request.Id, Samples: EngineHostWire.Samples(clip), SampleRate: HostVoice.SampleRate);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return new(request.Id, Cause: abandon.IsCancellationRequested ? EngineHostWire.Causes.Abandoned : EngineHostWire.Causes.StepFailed);
        }
    }

    private EngineHostAnswer Translate(EngineHostRequest request, CancellationToken abandon)
    {
        if (translation is null)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }

        try
        {
            var translated = translation.Translate(request, abandon);
            // A reply the target language's voice cannot say whole fails here, not after it is shown (Composition Engines).
            return translated.Text is { } text && request.To is { } to && frontEnds is { } said && !said.CanSay(text, to)
                ? new(request.Id, Cause: EngineHostWire.Causes.StepFailed)
                : translated;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return new(request.Id, Cause: abandon.IsCancellationRequested ? EngineHostWire.Causes.Abandoned : EngineHostWire.Causes.StepFailed);
        }
    }

    private EngineHostAnswer Recognize(EngineHostRequest request, CancellationToken abandon)
    {
        // Recognition is told its language and never guesses one (Composition Engines): only the four stored names.
        if (recognition is null || speech is null || request.Language is not ("en" or "ja" or "zh" or "es") || request.Samples is null)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }

        try
        {
            var samples = EngineHostWire.Samples(request.Samples);
            if (RecognizedText.IsSilent(samples))
            {
                return new(request.Id, Cause: EngineHostWire.Causes.NoSpeech);
            }

            var text = RecognizeAsync(recognition, speech, request.Language, samples, abandon).GetAwaiter().GetResult();
            return text is null
                ? new(request.Id, Cause: EngineHostWire.Causes.NoSpeech)
                : new(request.Id, Text: text);
        }
        catch (OperationCanceledException) when (abandon.IsCancellationRequested)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.Abandoned);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }
    }

    private static async Task<string?> RecognizeAsync(
        WhisperFactory factory, SpeechInRecording speech, string language, float[] samples, CancellationToken abandon)
    {
        var builder = factory.CreateBuilder()
            .WithLanguage(language)
            .WithThreads(Math.Max(1, Environment.ProcessorCount / 2))
            // RecognizedText judges by Whisper's probabilities, which two of its habits raise over noise until a phrase it
            // invents is nearly certain: decoding a window again at a raised temperature because it was unsure of it, and
            // reading what it wrote for the window before, where 30 seconds of noise have already given it the phrase. A
            // window that only repeats itself is still decoded again.
            .WithLogProbThreshold(float.MinValue)
            .WithMaxLastTextTokens(0);
        if (Stages.IsEnabled("Recognizing"))
        {
            // Only native progress establishes that cancellation would interrupt inference already in flight.
            builder.WithProgressHandler(_ => Stages.Write("Recognizing", null));
        }

        var (spoken, heard) = SpeechInRecording.Around(samples, speech.Runs(samples, abandon));
        var processor = builder.Build();
        try
        {
            List<RecognizedSegment> segments = [];
            await foreach (var segment in processor.ProcessAsync(spoken, abandon))
            {
                segments.Add(new(segment.Text, segment.Start, segment.End, [.. (segment.Tokens ?? [])
                    .Where(token => token.Id < RecognizedToken.EndOfText)
                    .Select(token => new RecognizedToken(token.Text ?? "", token.Probability))]));
            }

            return RecognizedText.From(segments, heard);
        }
        finally
        {
            // Whisper.net's enumeration ends at an abandon before the model stops; this waits until it has stopped.
            await processor.DisposeAsync();
        }
    }
}
